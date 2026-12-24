using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using ViewportForge.Core;
using ViewportForge.Rendering;
using WebGpuSharp;
using WebGpuSharp.FFI;
[assembly: InternalsVisibleTo("ViewportForge.RenderingTests")]
namespace ViewportForge.WebGPU;
internal enum BackendFault { None, PreEncode, Pass, Finish, PostSubmit, ReadTimeout, ReadMapFailure, ResizeCreation }

/// <summary>Owned offscreen WebGPU renderer. One owner thread; three completion-gated upload regions.</summary>
/// <remarks>RGBA8 UNORM numeric colors; explicit readback is qualification only. Optional Windows GPU surface copy; no zero-copy claim.</remarks>
public sealed unsafe partial class WebGpuBackend : IRenderBackend
{
    internal BackendFault FaultForTest { get; set; }
    private string? lastFailure;
    /// <summary>Last recoverable native-boundary exception type and message, bounded to 1024 characters; null before failure.</summary>
    public string? LastFailure { get { CheckThread(); return lastFailure; } }
    private InstanceHandle instance; private AdapterHandle adapter; private DeviceHandle device;
    private QueueHandle queue; private RenderPipelineHandle pipeline; private BufferHandle vertices;
    private TextureHandle target; private TextureViewHandle view;
    private readonly NativeCompletion request;
    private readonly NativeCompletion[] completions;
    private readonly Future[] futures = new Future[3];
    private readonly FrameTicket[] tickets = new FrameTicket[3];
    private readonly bool[] occupied = new bool[3];
    private readonly FrameScheduler scheduler = new(3);
    private readonly int owner = Environment.CurrentManagedThreadId, capacity;
    private ulong draws, uploads; private bool disposed, lost;
    // Two references: managed owner, and native device-lost callback (the last error callback).
    private struct ErrorState { internal int References, Failed; }
    private ErrorState* errors;
    /// <summary>Current target dimensions in physical pixels.</summary>
    private int width, height;
    /// <summary>Current target width in physical pixels.</summary>
    public int Width { get { CheckThread(); return width; } private set => width=value; }
    /// <summary>Current target dimensions in physical pixels.</summary>
    public int Height { get { CheckThread(); return height; } private set => height=value; }
    /// <summary>Selected adapter diagnostic description.</summary>
    public string AdapterDescription { get; private set; } = "";
    /// <summary>Whether Dawn reports an integrated or discrete GPU.</summary>
    public bool IsHardware { get; private set; }
    /// <summary>Submission/completion counters; resource size excludes opaque driver allocations. UploadedBytes counts successful queue writes, including frames whose later encoding fails.</summary>
    public RenderStatistics Statistics { get { CheckThread(); return new(scheduler.Submitted, scheduler.Completed, draws, uploads, disposed?0:scheduler.InFlight,
        (vertices==BufferHandle.Null?0UL:(ulong)(capacity*64*3))+(target==TextureHandle.Null?0UL:(ulong)Width*(ulong)Height*4)
        +(glyphVertices==BufferHandle.Null?0UL:(ulong)(capacity*64*3))+(glyphTexture==TextureHandle.Null?0UL:1024UL*1024), scheduler.Generation); } }
    /// <summary>Creates an owned device; invalid configuration is rejected before native initialization.</summary>
    public WebGpuBackend(int width, int height, int capacity = 8192, bool requireHardware = false)
    {
        if (width is < 0 or > 8192) throw new ArgumentOutOfRangeException(nameof(width));
        if (height is < 0 or > 8192) throw new ArgumentOutOfRangeException(nameof(height));
        if (capacity is < 1 or > 1048576) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity=capacity;
        request=new NativeCompletion();completions=[new(),new(),new()];
        try
        {
            var feature=InstanceFeatureName.TimedWaitAny;
            var id=new InstanceDescriptorFFI { RequiredFeatureCount=1, RequiredFeatures=&feature };
            instance=Own(WebGPU_FFI.CreateInstance(&id));
            var options=new RequestAdapterOptionsFFI();
            var future=instance.RequestAdapter(&options,new(){Mode=CallbackMode.WaitAnyOnly,Callback=&AdapterReady,Userdata1=request.Begin(NativeResultKind.Adapter)});
            var status=Wait(future,request,out var result);
            if(result!=0) adapter=Own(new AdapterHandle(result));
            if(status!=(int)RequestAdapterStatus.Success || adapter==AdapterHandle.Null) throw new InvalidOperationException("WebGPU adapter request failed");
            var info=adapter.GetInfo() ?? throw new InvalidOperationException("Missing adapter information");
            AdapterDescription=$"{info.Description ?? "Unknown"}; backend={info.BackendType}; type={info.AdapterType}"; IsHardware=info.AdapterType is AdapterType.IntegratedGPU or AdapterType.DiscreteGPU;
            if(requireHardware && !IsHardware) throw new InvalidOperationException("Physical GPU required");
            errors=(ErrorState*)NativeMemory.AllocZeroed((nuint)sizeof(ErrorState)); errors->References=2;
            var dd=new DeviceDescriptorFFI {
                UncapturedErrorCallbackInfo=new(){Callback=&Error,Userdata1=errors},
                DeviceLostCallbackInfo=new(){Mode=CallbackMode.AllowSpontaneous,Callback=&DeviceLost,Userdata1=errors}};
            future=adapter.RequestDevice(&dd,new(){Mode=CallbackMode.WaitAnyOnly,Callback=&DeviceReady,Userdata1=request.Begin(NativeResultKind.Device)});
            status=Wait(future,request,out result);
            if(result!=0) device=Own(new DeviceHandle(result));
            if(status!=(int)RequestDeviceStatus.Success || device==DeviceHandle.Null) throw new InvalidOperationException("WebGPU device request failed");
            queue=Own(device.GetQueue());
            var bd=new BufferDescriptorFFI { Size=(ulong)(capacity*64*3), Usage=BufferUsage.Vertex|BufferUsage.CopyDst|BufferUsage.Storage };
            vertices=Own(device.CreateBuffer(&bd));
            Width=width; Height=height; CreatePipeline(); CreateTarget();
            if(IsLost()) throw new InvalidOperationException("WebGPU initialization failed");
        }
        catch { Dispose(); throw; }
    }
    private void CheckThread() { if(owner!=Environment.CurrentManagedThreadId) throw new InvalidOperationException("Render operations require their owner thread"); }
    private bool IsLost() { if(!lost && errors!=null && Volatile.Read(ref errors->Failed)!=0) { lost=true; scheduler.Invalidate(); } return lost; }
    private RenderStatus State() { CheckThread(); return disposed?RenderStatus.Disposed:IsLost()?RenderStatus.DeviceLost:RenderStatus.Success; }
    /// <summary>Submits a stable ordered batch without waiting or reading pixels. Full upload slots return Busy.</summary>
    public RenderStatus TryRender(ReadOnlySpan<Primitive> primitives, Vector4 clearColor, out FrameTicket ticket)
    {
        ticket=default; var state=State(); if(state!=RenderStatus.Success) return state;
        if(primitives.Length>capacity || !ValidColor(clearColor)) return RenderStatus.InvalidInput;
        foreach(var primitive in primitives) if(!primitive.IsValid) return RenderStatus.InvalidInput;
        if(Width==0 || Height==0) return RenderStatus.Suspended;
        int slot=Array.IndexOf(occupied,false); if(slot<0) return RenderStatus.Busy;
        state=scheduler.TryReserve(out ticket); if(state!=RenderStatus.Success) return state;
        CommandEncoderHandle encoder=default; RenderPassEncoderHandle pass=default; CommandBufferHandle command=default;
        bool submitted=false;
        try
        {
            Inject(BackendFault.PreEncode);
            encoder=Own(device.CreateCommandEncoder(null));
            if(PrimitiveProducer is {} producer)
                uploads+=producer.Encode(device,queue,encoder,vertices,(ulong)(slot*capacity*64),primitives);
            else
            {
                if(!primitives.IsEmpty)fixed(Primitive* data=primitives)queue.WriteBuffer(vertices,(ulong)(slot*capacity*64),data,(nuint)(primitives.Length*64));
                uploads+=(ulong)primitives.Length*64;
            }
            var color=new RenderPassColorAttachmentFFI {View=view,LoadOp=LoadOp.Clear,StoreOp=StoreOp.Store,
                ClearValue=new(clearColor.X*clearColor.W,clearColor.Y*clearColor.W,clearColor.Z*clearColor.W,clearColor.W)};
            var pd=new RenderPassDescriptorFFI {ColorAttachmentCount=1,ColorAttachments=&color};
            pass=Own(encoder.BeginRenderPass(&pd)); Inject(BackendFault.Pass); pass.SetPipeline(pipeline);
            if(!primitives.IsEmpty) {pass.SetVertexBuffer(0,vertices,(ulong)(slot*capacity*64),(ulong)(primitives.Length*64)); pass.Draw(6,(uint)primitives.Length,0,0);}
            pass.End(); Inject(BackendFault.Finish); command=Own(encoder.Finish(null)); queue.Submit(command); submitted=true; if(!primitives.IsEmpty)draws++;
            scheduler.Submit(ticket); occupied[slot]=true; tickets[slot]=ticket;
            Inject(BackendFault.PostSubmit);
            futures[slot]=queue.OnSubmittedWorkDone(new(){Mode=CallbackMode.WaitAnyOnly,Callback=&QueueReady,Userdata1=completions[slot].Begin()}); return IsLost()?RenderStatus.DeviceLost:RenderStatus.Success;
        }
        catch(Exception error) when(error is not OutOfMemoryException and not AccessViolationException)
        {
            RecordFailure(error);
            // Once submitted, native work owns its references; never make this region reusable on an untracked queue.
            if(submitted) Lose(); else scheduler.Cancel(ticket);
            ticket=default;
            return submitted||IsLost()?RenderStatus.DeviceLost:RenderStatus.Busy;
        }
        catch {if(submitted)Lose();else scheduler.Cancel(ticket);ticket=default;throw;}
        finally {Release(ref command);Release(ref pass);Release(ref encoder);}
    }
    /// <summary>Retires queue callbacks with zero-time WaitAny; does not block for rendering.</summary>
    public RenderStatus Poll()
    {
        var state=State();if(state!=RenderStatus.Success)return state;
        for(int i=0;i<3;i++) if(occupied[i])
        {
            var wait=new FutureWaitInfo{Future=futures[i]}; var status=instance.WaitAny(1,&wait,0);
            if(status==WaitStatus.Success && wait.Completed)
            { if(completions[i].Take()!=(int)QueueWorkDoneStatus.Success) {lost=true;scheduler.Invalidate();return RenderStatus.DeviceLost;} scheduler.Complete(tickets[i]);occupied[i]=false; }
        }
        return IsLost()?RenderStatus.DeviceLost:RenderStatus.Success;
    }
    /// <summary>Waits for outstanding work up to the caller's bounded timeout.</summary>
    public RenderStatus WaitIdle(TimeSpan timeout)
    {
        var state=State();if(state!=RenderStatus.Success)return state;
        if(timeout<TimeSpan.Zero || timeout>TimeSpan.FromMinutes(1))return RenderStatus.InvalidInput;
        long start=System.Diagnostics.Stopwatch.GetTimestamp();
        while(scheduler.InFlight!=0)
        {
            state=Poll();if(state!=RenderStatus.Success)return state;if(scheduler.InFlight==0)break;
            var remaining=timeout-System.Diagnostics.Stopwatch.GetElapsedTime(start);if(remaining<=TimeSpan.Zero)return RenderStatus.Busy;
            int slot=Array.FindIndex(occupied,x=>x);var wait=new FutureWaitInfo{Future=futures[slot]};
            instance.WaitAny(1,&wait,(ulong)Math.Min(remaining.TotalNanoseconds,10_000_000_000));
        }
        return RenderStatus.Success;
    }
    /// <summary>Replaces the target only after all submitted work has retired; zero dimensions suspend.</summary>
    public RenderStatus TryResize(int width,int height)
    {
        var state=State();if(state!=RenderStatus.Success)return state;
        if(width is <0 or >8192 || height is <0 or >8192)return RenderStatus.InvalidInput;
        if(width==Width && height==Height)return RenderStatus.Success;
        if(scheduler.InFlight!=0)return RenderStatus.Busy;
        TextureHandle nextTarget=default; TextureViewHandle nextView=default; RenderPipelineHandle nextPipeline=default, nextGlyphPipeline=default; BindGroupHandle nextGlyphGroup=default;
        try
        {
            nextPipeline=CreatePipeline(width,height);
            if(glyphPipeline!=RenderPipelineHandle.Null) {nextGlyphPipeline=CreatePipeline(width,height,GlyphShader);nextGlyphGroup=CreateGlyphGroup(nextGlyphPipeline);}
            if(width!=0 && height!=0) {
                nextTarget=Own(device.CreateTexture(new TextureDescriptor{Size=new((uint)width,(uint)height,1),Format=TextureFormat.RGBA8Unorm,Usage=TextureUsage.RenderAttachment|TextureUsage.CopySrc|TextureUsage.TextureBinding,Dimension=TextureDimension.D2}));
                nextView=Own(nextTarget.CreateView(null));
            }
            Inject(BackendFault.ResizeCreation);
            if(IsLost())return RenderStatus.DeviceLost;
            Release(ref view);Release(ref target);Release(ref pipeline);
            view=nextView;nextView=default;target=nextTarget;nextTarget=default;pipeline=nextPipeline;nextPipeline=default;
            if(nextGlyphPipeline!=RenderPipelineHandle.Null){Release(ref glyphGroup);Release(ref glyphPipeline);glyphGroup=nextGlyphGroup;nextGlyphGroup=default;glyphPipeline=nextGlyphPipeline;nextGlyphPipeline=default;}
            Width=width;Height=height;return RenderStatus.Success;
        }
        catch(Exception error) when(error is not OutOfMemoryException and not AccessViolationException) {RecordFailure(error);return IsLost()?RenderStatus.DeviceLost:RenderStatus.Busy;}
        finally {Release(ref nextView);Release(ref nextTarget);Release(ref nextPipeline);Release(ref nextGlyphGroup);Release(ref nextGlyphPipeline);}
    }
    private void CreateTarget()
    {
        if(Width==0 || Height==0)return;
        target=Own(device.CreateTexture(new TextureDescriptor{Size=new((uint)Width,(uint)Height,1),Format=TextureFormat.RGBA8Unorm,Usage=TextureUsage.RenderAttachment|TextureUsage.CopySrc|TextureUsage.TextureBinding,Dimension=TextureDimension.D2}));
        view=Own(target.CreateView(null));
    }
    /// <summary>Qualification-only RGBA readback. Waits up to ten seconds; strips WebGPU row padding.</summary>
    public RenderStatus ReadPixels(Span<byte> destination)
    {
        var state=State();if(state!=RenderStatus.Success)return state;
        if(Width==0 || Height==0)return RenderStatus.Suspended;
        if(destination.Length<Width*Height*4)return RenderStatus.InvalidInput;
        state=WaitIdle(TimeSpan.FromSeconds(10));if(state!=RenderStatus.Success)return state;
        uint stride=(uint)((Width*4+255)&~255);ulong size=stride*(ulong)Height;
        BufferHandle buffer=default;CommandEncoderHandle encoder=default;CommandBufferHandle command=default;bool mapped=false;
        // Each read owns separate callback userdata. A late callback cannot collide with a subsequent operation.
        using var completion=new NativeCompletion();
        try
        {
            var bd=new BufferDescriptorFFI{Size=size,Usage=BufferUsage.CopyDst|BufferUsage.MapRead};buffer=Own(device.CreateBuffer(&bd));
            encoder=Own(device.CreateCommandEncoder(null));var from=new TexelCopyTextureInfoFFI{Texture=target};
            var to=new TexelCopyBufferInfoFFI{Buffer=buffer,Layout=new(){BytesPerRow=stride,RowsPerImage=(uint)Height}};var extent=new Extent3D((uint)Width,(uint)Height,1);
            encoder.CopyTextureToBuffer(&from,&to,&extent);command=Own(encoder.Finish(null));queue.Submit(command);
            var future=buffer.MapAsync(MapMode.Read,0,(nuint)size,new(){Mode=CallbackMode.WaitAnyOnly,Callback=&Mapped,Userdata1=completion.Begin()});
            Inject(BackendFault.ReadTimeout);
            int mapStatus=Wait(future,completion,out _);
            Inject(BackendFault.ReadMapFailure);
            if(mapStatus!=(int)MapAsyncStatus.Success){Lose();return RenderStatus.DeviceLost;}
            mapped=true;var pointer=buffer.GetConstMappedRange(0,(nuint)size);if(pointer==null){Lose();return RenderStatus.DeviceLost;}
            for(int y=0;y<Height;y++)new ReadOnlySpan<byte>((byte*)pointer+y*stride,Width*4).CopyTo(destination.Slice(y*Width*4,Width*4));
            return IsLost()?RenderStatus.DeviceLost:RenderStatus.Success;
        }
        catch(Exception error) when(error is not OutOfMemoryException and not AccessViolationException) {RecordFailure(error);Lose();return RenderStatus.DeviceLost;}
        finally {if(mapped)buffer.Unmap();Release(ref command);Release(ref encoder);Release(ref buffer);}
    }
    internal void DestroyDeviceForTest() {CheckThread();device.Destroy();lost=true;scheduler.Invalidate();}
    private void RecordFailure(Exception error) {string message=error.GetType().Name+": "+error.Message;lastFailure=message.Length<=1024?message:message[..1024];}
    private void Lose() {if(!lost){lost=true;scheduler.Invalidate();}}
    private void Inject(BackendFault point) {if(FaultForTest==point)throw new InvalidOperationException("Injected native-boundary failure");}
    private static bool ValidColor(Vector4 c)=>float.IsFinite(c.X)&&float.IsFinite(c.Y)&&float.IsFinite(c.Z)&&float.IsFinite(c.W)&&c.X>=0&&c.Y>=0&&c.Z>=0&&c.W>=0&&c.X<=1&&c.Y<=1&&c.Z<=1&&c.W<=1;
    private int Wait(Future future,NativeCompletion completion,out nuint result)
    {var info=new FutureWaitInfo{Future=future};if(instance.WaitAny(1,&info,10_000_000_000)!=WaitStatus.Success||!info.Completed)throw new TimeoutException("WebGPU callback timeout");return completion.Take(out result);}
    private static T Own<T>(T value) where T:unmanaged,IWebGpuHandle<T>,IEquatable<T> => T.IsNull(value)?throw new InvalidOperationException("Null WebGPU creation handle"):value;
    private static void Release<T>(ref T value) where T:unmanaged,IWebGpuHandle<T>,IEquatable<T> {var old=value;value=T.Null;if(!T.IsNull(old))T.Release(old);}
    /// <summary>Releases creation references. Native submissions retain their own resource references.</summary>
    public void Dispose()
    {
        CheckThread();if(disposed)return;
        try {if(!IsLost()&&queue!=QueueHandle.Null)WaitIdle(TimeSpan.FromSeconds(10));}
        finally
        {
            disposed=true;ReleaseSurfaceResources();ReleaseGlyphResources();Release(ref view);Release(ref target);Release(ref vertices);Release(ref pipeline);Release(ref queue);Release(ref device);Release(ref adapter);Release(ref instance);
            request.Dispose();foreach(var completion in completions)completion.Dispose();
            var owned=errors;errors=null;if(owned!=null)ReleaseError(owned);
        }
    }
    private static void ReleaseError(ErrorState* state){if(Interlocked.Decrement(ref state->References)==0)NativeMemory.Free(state);}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])] private static void AdapterReady(RequestAdapterStatus s,AdapterHandle v,StringViewFFI m,void* p,void* u)=>NativeCompletion.Complete(p,(int)s,(nuint)v);
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])] private static void DeviceReady(RequestDeviceStatus s,DeviceHandle v,StringViewFFI m,void* p,void* u)=>NativeCompletion.Complete(p,(int)s,(nuint)v);
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])] private static void QueueReady(QueueWorkDoneStatus s,StringViewFFI m,void* p,void* u)=>NativeCompletion.Complete(p,(int)s);
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])] private static void Mapped(MapAsyncStatus s,StringViewFFI m,void* p,void* u)=>NativeCompletion.Complete(p,(int)s);
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])] private static void Error(DeviceHandle* d,ErrorType t,StringViewFFI m,void* p,void* u){if(p!=null)Volatile.Write(ref ((ErrorState*)p)->Failed,1);try{Console.Error.WriteLine($"WebGPU {t}: {Encoding.UTF8.GetString(m.AsSpan())}");}catch{/* Native callbacks must never propagate diagnostics failures. */}}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])] private static void DeviceLost(DeviceHandle* d,DeviceLostReason r,StringViewFFI m,void* p,void* u){if(p==null)return;var s=(ErrorState*)p;Volatile.Write(ref s->Failed,1);ReleaseError(s);}
    private void CreatePipeline() => pipeline=CreatePipeline(Width,Height);
    private RenderPipelineHandle CreatePipeline(int width,int height)
        => CreatePipeline(width,height,Shader);
    private RenderPipelineHandle CreatePipeline(int width,int height,string template)
    {
        // A target-specific constant avoids a uniform allocation and bind group on each frame.
        string source=template.Replace("TARGET_WIDTH",Math.Max(1,width).ToString(System.Globalization.CultureInfo.InvariantCulture)+".0").Replace("TARGET_HEIGHT",Math.Max(1,height).ToString(System.Globalization.CultureInfo.InvariantCulture)+".0");
        var bytes=Encoding.UTF8.GetBytes(source);ShaderModuleHandle shader=default;
        try {fixed(byte* code=bytes)fixed(byte* vs="vs"u8)fixed(byte* fs="fs"u8)
        {
            var wgsl=new ShaderSourceWGSLFFI{Chain=new(){SType=SType.ShaderSourceWGSL},Code=StringViewFFI.CreateExplicitlySized(code,bytes.Length)};
            var sd=new ShaderModuleDescriptorFFI{NextInChain=&wgsl.Chain};shader=Own(device.CreateShaderModule(&sd));
            var blend=new BlendState{Color=new(){Operation=BlendOperation.Add,SrcFactor=BlendFactor.One,DstFactor=BlendFactor.OneMinusSrcAlpha},Alpha=new(){Operation=BlendOperation.Add,SrcFactor=BlendFactor.One,DstFactor=BlendFactor.OneMinusSrcAlpha}};
            var color=new ColorTargetStateFFI{Format=TextureFormat.RGBA8Unorm,Blend=&blend,WriteMask=ColorWriteMask.All};
            var fragment=new FragmentStateFFI{Module=shader,EntryPoint=StringViewFFI.CreateExplicitlySized(fs,2),TargetCount=1,Targets=&color};
            VertexAttribute* attributes=stackalloc VertexAttribute[4];for(uint i=0;i<4;i++)attributes[i]=new(){Format=VertexFormat.Float32x4,Offset=i*16,ShaderLocation=i};
            var layout=new VertexBufferLayoutFFI{ArrayStride=64,StepMode=VertexStepMode.Instance,AttributeCount=4,Attributes=attributes};
            var pd=new RenderPipelineDescriptorFFI{Vertex=new(){Module=shader,EntryPoint=StringViewFFI.CreateExplicitlySized(vs,2),BufferCount=1,Buffers=&layout},Fragment=&fragment,Primitive=new(){Topology=PrimitiveTopology.TriangleList}};
            return Own(device.CreateRenderPipeline(&pd));
        }}finally{Release(ref shader);}
    }
    private const string Shader="""
struct Out { @builtin(position) position:vec4f, @location(0) geometry:vec4f, @location(1) clip:vec4f, @location(2) color:vec4f, @location(3) parameters:vec4f };
@vertex fn vs(@builtin(vertex_index) index:u32,@location(0) g:vec4f,@location(1) clip:vec4f,@location(2) color:vec4f,@location(3) p:vec4f)->Out {
 let corners=array<vec2f,6>(vec2f(0,0),vec2f(1,0),vec2f(0,1),vec2f(0,1),vec2f(1,0),vec2f(1,1));
 var lo=g.xy-vec2f(0.5);var hi=g.xy+g.zw+vec2f(0.5);
 if(p.x==2.0){lo=min(g.xy,g.zw)-vec2f(p.y*0.5+0.5);hi=max(g.xy,g.zw)+vec2f(p.y*0.5+0.5);}
 // Bound rasterization work before expansion, retaining the exact half-open fragment clip below.
 lo=max(lo,max(clip.xy,vec2f(0)));hi=min(hi,min(clip.xy+clip.zw,vec2f(TARGET_WIDTH,TARGET_HEIGHT)));hi=max(lo,hi);
 let pixel=mix(lo,hi,corners[index]);var out:Out;
 out.position=vec4f(pixel.x/TARGET_WIDTH*2.0-1.0,1.0-pixel.y/TARGET_HEIGHT*2.0,0,1);
 out.geometry=g;out.clip=clip;out.color=color;out.parameters=p;return out;
}
@fragment fn fs(in:Out)->@location(0) vec4f {
 let q=in.position.xy;let g=in.geometry;let p=in.parameters;
 if(q.x<in.clip.x || q.y<in.clip.y || q.x>=in.clip.x+in.clip.z || q.y>=in.clip.y+in.clip.w){discard;}
 var distance=0.0;
 if(p.x==2.0){if(p.y==0.0){discard;}let segment=g.zw-g.xy;let length2=dot(segment,segment);var t=0.0;if(length2>0.0){t=clamp(dot(q-g.xy,segment)/length2,0.0,1.0);}distance=length(q-g.xy-t*segment)-p.y*0.5;}
 else {if(g.z==0.0 || g.w==0.0){discard;}let halfsize=g.zw*0.5;let local=q-(g.xy+halfsize);if(p.x==1.0){distance=length(local)-halfsize.x;}else{let d=abs(local)-halfsize;distance=length(max(d,vec2f(0)))+min(max(d.x,d.y),0.0);}}
 let alpha=in.color.a*clamp(0.5-distance,0.0,1.0);return vec4f(in.color.rgb*alpha,alpha);
}
""";
}
