using System.Runtime.InteropServices;
using System.Text;
using ViewportForge.Rendering;
using WebGpuSharp;
using WebGpuSharp.FFI;
namespace ViewportForge.WebGPU;
/// <summary>Presentation submissions and GPU completions; these do not measure monitor presentation.</summary>
public readonly record struct PresentationStatistics(ulong Submitted, ulong Completed, int InFlight);
public sealed unsafe partial class WebGpuBackend
{
    private SurfaceHandle presentationSurface;
    private RenderPipelineHandle presentationPipeline;
    private BindGroupHandle presentationGroup;
    private TextureViewHandle presentationSource;
    private TextureFormat presentationFormat;
    private CompositeAlphaMode presentationAlpha;
    private PresentMode presentationMode;
    private int presentationWidth, presentationHeight;
    private readonly NativeCompletion?[] presentationCallbacks = new NativeCompletion?[3];
    private readonly Future[] presentationFutures = new Future[3];
    private readonly bool[] presentationPending = new bool[3];
    private ulong presentationSubmitted,presentationCompleted;
    /// <summary>Bounded presentation queue counters.</summary>
    public PresentationStatistics PresentationStatistics {get {CheckThread();return new(presentationSubmitted,presentationCompleted,disposed?0:presentationPending.Count(x=>x));}}
    /// <summary>Connects the owned device to a caller-owned Windows HWND.</summary>
    public RenderStatus ConfigureSurface(nint hwnd) => ConfigureSurface(hwnd,false);
    /// <summary>Prefer tear-free latest-frame presentation when advertised, otherwise retain FIFO.</summary>
    public RenderStatus ConfigureSurface(nint hwnd,bool preferMailbox)
    {
        var state=State();if(state!=RenderStatus.Success)return state;
        if(!OperatingSystem.IsWindows() || hwnd==0 || !IsWindow(hwnd) || presentationSurface!=SurfaceHandle.Null)return RenderStatus.InvalidInput;
        try {
            for(int i=0;i<3;i++)presentationCallbacks[i]??=new NativeCompletion();
            var source=new SurfaceSourceWindowsHWNDFFI {Chain=new(){SType=SType.SurfaceSourceWindowsHWND},Hwnd=(void*)hwnd,Hinstance=(void*)GetModuleHandle(null)};
            var descriptor=new SurfaceDescriptorFFI {NextInChain=&source.Chain};presentationSurface=Own(instance.CreateSurface(&descriptor));
            var caps=new SurfaceCapabilitiesFFI();
            try {
                if(presentationSurface.GetCapabilities(adapter,&caps)!=Status.Success || caps.AlphaModeCount==0 || caps.PresentModeCount==0 || (caps.Usages&TextureUsage.RenderAttachment)==0)throw new InvalidOperationException("Incompatible surface");
                presentationFormat=TextureFormat.Undefined;
                for(nuint i=0;i<caps.FormatCount;i++)if(caps.Formats[i] is TextureFormat.BGRA8Unorm or TextureFormat.RGBA8Unorm)presentationFormat=caps.Formats[i];
                if(presentationFormat==TextureFormat.Undefined)throw new InvalidOperationException("Unsupported surface color format");
                presentationAlpha=caps.AlphaModes[0];
                presentationMode=SelectPolicy(new(caps.PresentModes,checked((int)caps.PresentModeCount)),preferMailbox);
                for(nuint i=0;i<caps.AlphaModeCount;i++)if(caps.AlphaModes[i]==CompositeAlphaMode.Opaque)presentationAlpha=CompositeAlphaMode.Opaque;
            } finally {WebGPU_FFI.SurfaceCapabilitiesFreeMembers(caps);}
            CreatePresentationPipeline();return RenderStatus.Success;
        } catch(Exception error) when(error is not OutOfMemoryException and not AccessViolationException){RecordFailure(error);Release(ref presentationPipeline);Release(ref presentationSurface);return RenderStatus.InvalidInput;}
    }
    /// <summary>Retires completed presentation callbacks without blocking.</summary>
    public RenderStatus PollPresentation()
    {
        var state=State();if(state!=RenderStatus.Success)return state;
        for(int i=0;i<3;i++)if(presentationPending[i]) {var wait=new FutureWaitInfo {Future=presentationFutures[i]};if(instance.WaitAny(1,&wait,0)==WaitStatus.Success && wait.Completed){if(presentationCallbacks[i]!.Take()!=(int)QueueWorkDoneStatus.Success){Lose();return RenderStatus.DeviceLost;}presentationPending[i]=false;presentationCompleted++;}}
        return IsLost()?RenderStatus.DeviceLost:RenderStatus.Success;
    }
    /// <summary>GPU-only fullscreen copy from the offscreen target to the HWND swapchain.</summary>
    public RenderStatus TryPresent()
    {
        var state=PollPresentation();if(state!=RenderStatus.Success)return state;
        if(presentationSurface==SurfaceHandle.Null)return RenderStatus.InvalidInput;
        if(Width==0 || Height==0)return RenderStatus.Suspended;
        int slot=Array.IndexOf(presentationPending,false);if(slot<0)return RenderStatus.Busy;
        TextureHandle texture=default;TextureViewHandle output=default;CommandEncoderHandle encoder=default;RenderPassEncoderHandle pass=default;CommandBufferHandle command=default;bool submitted=false;
        try {
            if(presentationWidth!=Width || presentationHeight!=Height){if(presentationPending.Any(x=>x))return RenderStatus.Busy;var config=new SurfaceConfigurationFFI {Device=device,Width=(uint)Width,Height=(uint)Height,Format=presentationFormat,Usage=TextureUsage.RenderAttachment,AlphaMode=presentationAlpha,PresentMode=presentationMode};presentationSurface.Configure(&config);presentationWidth=Width;presentationHeight=Height;}
            if(presentationSource!=view){var layout=presentationPipeline.GetBindGroupLayout(0);try {var entry=new BindGroupEntryFFI {Binding=0,TextureView=view};var bd=new BindGroupDescriptorFFI {Layout=layout,EntryCount=1,Entries=&entry};var next=Own(device.CreateBindGroup(&bd));Release(ref presentationGroup);presentationGroup=next;presentationSource=view;}finally{Release(ref layout);}}
            var acquired=new SurfaceTextureFFI();presentationSurface.GetCurrentTexture(&acquired);texture=acquired.Texture;
            if(acquired.Status==SurfaceGetCurrentTextureStatus.Timeout)return RenderStatus.Busy;
            if(acquired.Status is SurfaceGetCurrentTextureStatus.Outdated or SurfaceGetCurrentTextureStatus.Lost){presentationWidth=0;presentationHeight=0;return RenderStatus.Busy;}
            if(acquired.Status is not SurfaceGetCurrentTextureStatus.SuccessOptimal and not SurfaceGetCurrentTextureStatus.SuccessSuboptimal){Lose();return RenderStatus.DeviceLost;}
            output=Own(texture.CreateView(null));encoder=Own(device.CreateCommandEncoder(null));var attachment=new RenderPassColorAttachmentFFI {View=output,LoadOp=LoadOp.Clear,StoreOp=StoreOp.Store,ClearValue=new(0,0,0,1)};var pd=new RenderPassDescriptorFFI {ColorAttachmentCount=1,ColorAttachments=&attachment};pass=Own(encoder.BeginRenderPass(&pd));pass.SetPipeline(presentationPipeline);pass.SetBindGroup(0,presentationGroup,0,null);pass.Draw(3,1,0,0);pass.End();command=Own(encoder.Finish(null));queue.Submit(command);submitted=true;presentationPending[slot]=true;presentationSubmitted++;
            presentationFutures[slot]=queue.OnSubmittedWorkDone(new(){Mode=CallbackMode.WaitAnyOnly,Callback=&QueueReady,Userdata1=presentationCallbacks[slot]!.Begin()});
            if(presentationSurface.Present()!=Status.Success){Lose();return RenderStatus.DeviceLost;}return IsLost()?RenderStatus.DeviceLost:RenderStatus.Success;
        }catch(Exception error) when(error is not OutOfMemoryException and not AccessViolationException){RecordFailure(error);if(submitted)Lose();return submitted||IsLost()?RenderStatus.DeviceLost:RenderStatus.Busy;}
        finally {Release(ref command);Release(ref pass);Release(ref encoder);Release(ref output);Release(ref texture);}
    }
    private void CreatePresentationPipeline()
    {
        const string source="""
@group(0) @binding(0) var image:texture_2d<f32>;
@vertex fn vs(@builtin(vertex_index) index:u32)->@builtin(position) vec4f {let p=array<vec2f,3>(vec2f(-1,-1),vec2f(3,-1),vec2f(-1,3));return vec4f(p[index],0,1);}
@fragment fn fs(@builtin(position) position:vec4f)->@location(0) vec4f {return textureLoad(image,vec2i(position.xy),0);}
""";
        var bytes=Encoding.UTF8.GetBytes(source);ShaderModuleHandle module=default;
        try {fixed(byte* code=bytes)fixed(byte* vs="vs"u8)fixed(byte* fs="fs"u8){var wgsl=new ShaderSourceWGSLFFI {Chain=new(){SType=SType.ShaderSourceWGSL},Code=StringViewFFI.CreateExplicitlySized(code,bytes.Length)};var sd=new ShaderModuleDescriptorFFI {NextInChain=&wgsl.Chain};module=Own(device.CreateShaderModule(&sd));var color=new ColorTargetStateFFI {Format=presentationFormat,WriteMask=ColorWriteMask.All};var fragment=new FragmentStateFFI {Module=module,EntryPoint=StringViewFFI.CreateExplicitlySized(fs,2),TargetCount=1,Targets=&color};var pd=new RenderPipelineDescriptorFFI {Vertex=new(){Module=module,EntryPoint=StringViewFFI.CreateExplicitlySized(vs,2)},Fragment=&fragment,Primitive=new(){Topology=PrimitiveTopology.TriangleList}};presentationPipeline=Own(device.CreateRenderPipeline(&pd));}}finally{Release(ref module);}
    }
    // Native submissions own references to resources after Submit. NativeCompletion preserves
    // a separate callback reference when teardown precedes a delayed queue callback.
    private void ReleaseSurfaceResources(){Release(ref presentationGroup);Release(ref presentationPipeline);Release(ref presentationSurface);presentationSource=default;foreach(var callback in presentationCallbacks)callback?.Dispose();}
    [DllImport("user32")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool IsWindow(nint hwnd);
    [DllImport("kernel32",EntryPoint="GetModuleHandleW",CharSet=CharSet.Unicode)]private static extern nint GetModuleHandle(string? name);
}
