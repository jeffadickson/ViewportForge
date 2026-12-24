using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using WebGpuSharp;
using WebGpuSharp.FFI;
using ViewportForge.WebGPU;
[assembly: InternalsVisibleTo("ViewportForge.ReductionTests")]
namespace ViewportForge.ReductionProbe;
internal enum ComputeFault { None, PreEncode, PostSubmit, BeforeMap }
/// <summary>Sequential, owner-thread f32 compute feasibility experiment. No framebuffer or timestamp queries.</summary>
public sealed unsafe class ComputeReducer : IDisposable
{
    private InstanceHandle instance; private AdapterHandle adapter; private DeviceHandle device; private QueueHandle queue;
    private BufferHandle input,output,parameters,readback; private ComputePipelineHandle pipeline;private BindGroupHandle group;
    private NativeCompletion completion=null!; private readonly int owner=Environment.CurrentManagedThreadId;
    private readonly int count,bins; private bool disposed,faulted,uploaded;private int errorBaseline;
    internal ComputeFault FaultForTest { get;set; }
    internal static int LiveReferences => Volatile.Read(ref references);
    internal static int NativeStates => NativeCompletion.LiveStates;
    private static int references;
    private static int errors,active;private bool ownsGate;
    public string AdapterDescription {get;private set;}="";
    public bool IsHardware {get;private set;}
    public ulong UploadBytes {get;private set;}
    public int WorkgroupCount => bins;
    /// <summary>Validates all input before native initialization; GPU execution is explicitly opt-in.</summary>
    public ComputeReducer(ReadOnlySpan<float> samples,int bins,bool allowSoftware=false)
    {
        CpuReduction.Validate(samples,bins);
        if(Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS")!="1")throw new InvalidOperationException("Set VIEWPORTFORGE_NATIVE_GPU_TESTS=1 for native compute");
        if(Interlocked.CompareExchange(ref active,1,0)!=0)throw new InvalidOperationException("One compute experiment at a time");ownsGate=true;
        count=samples.Length;this.bins=bins;errorBaseline=Volatile.Read(ref errors);
        try {
            completion=new();var feature=InstanceFeatureName.TimedWaitAny;var id=new InstanceDescriptorFFI{RequiredFeatureCount=1,RequiredFeatures=&feature};instance=Own(WebGPU_FFI.CreateInstance(&id));
            var options=new RequestAdapterOptionsFFI(); var future=instance.RequestAdapter(&options,new(){Mode=CallbackMode.WaitAnyOnly,Callback=&AdapterReady,Userdata1=completion.Begin(NativeResultKind.Adapter)});
            var status=Wait(future,out var result);if(result!=0)adapter=Own(new AdapterHandle(result));if(status!=(int)RequestAdapterStatus.Success)throw new InvalidOperationException("Adapter request failed");
            var info=adapter.GetInfo()??throw new InvalidOperationException("Missing adapter information");AdapterDescription=$"{info.Description}; device={info.Device}; {info.BackendType}; {info.AdapterType}";IsHardware=info.AdapterType is AdapterType.IntegratedGPU or AdapterType.DiscreteGPU;
            if(!allowSoftware&&!IsHardware)throw new InvalidOperationException("Physical GPU required; software needs --allow-software");
            var dd=new DeviceDescriptorFFI{UncapturedErrorCallbackInfo=new(){Callback=&Error},DeviceLostCallbackInfo=new(){Mode=CallbackMode.AllowSpontaneous,Callback=&Lost}};
            future=adapter.RequestDevice(&dd,new(){Mode=CallbackMode.WaitAnyOnly,Callback=&DeviceReady,Userdata1=completion.Begin(NativeResultKind.Device)});status=Wait(future,out result);if(result!=0)device=Own(new DeviceHandle(result));if(status!=(int)RequestDeviceStatus.Success)throw new InvalidOperationException("Device request failed");queue=Own(device.GetQueue());
            var limits=device.GetLimits();if(limits.MaxComputeInvocationsPerWorkgroup<64||limits.MaxComputeWorkgroupSizeX<64||limits.MaxComputeWorkgroupStorageSize<1024||limits.MaxComputeWorkgroupsPerDimension<(uint)bins||limits.MaxStorageBufferBindingSize<(ulong)Math.Max(4,count*4)||limits.MaxBufferSize<(ulong)Math.Max(4,count*4)||limits.MaxStorageBuffersPerShaderStage<2||limits.MaxUniformBuffersPerShaderStage<1)throw new NotSupportedException("Negotiated device limits cannot execute bounded reduction");
            // This experiment stays within baseline WebGPU limits: 64 lanes, 1KiB workgroup storage,
            // <=64MB storage binding, <=4096 workgroups, three bindings. Unsupported creation fails closed.
            input=Buffer((ulong)Math.Max(4,count*4),BufferUsage.Storage|BufferUsage.CopyDst);
            output=Buffer((ulong)bins*16,BufferUsage.Storage|BufferUsage.CopySrc);
            readback=Buffer((ulong)bins*16,BufferUsage.CopyDst|BufferUsage.MapRead);parameters=Buffer(16,BufferUsage.Uniform|BufferUsage.CopyDst);
            uint* p=stackalloc uint[4]{(uint)count,(uint)bins,0,0};queue.WriteBuffer(parameters,0,p,16);
            CreatePipeline();Check();
        } catch {Dispose();throw;}
    }
    private BufferHandle Buffer(ulong bytes,BufferUsage usage){var d=new BufferDescriptorFFI{Size=bytes,Usage=usage};return Own(device.CreateBuffer(&d));}
    private void CreatePipeline()
    {
        using var stream=typeof(ComputeReducer).Assembly.GetManifestResourceStream("ReductionProbe.reduce.wgsl")??throw new InvalidOperationException("Missing WGSL");using var reader=new StreamReader(stream);var bytes=Encoding.UTF8.GetBytes(reader.ReadToEnd());ShaderModuleHandle shader=default;BindGroupLayoutHandle layout=default;
        try {fixed(byte* code=bytes)fixed(byte* entry="reduce"u8){var wgsl=new ShaderSourceWGSLFFI{Chain=new(){SType=SType.ShaderSourceWGSL},Code=StringViewFFI.CreateExplicitlySized(code,bytes.Length)};var sd=new ShaderModuleDescriptorFFI{NextInChain=&wgsl.Chain};shader=Own(device.CreateShaderModule(&sd));var pd=new ComputePipelineDescriptorFFI{Compute=new(){Module=shader,EntryPoint=StringViewFFI.CreateExplicitlySized(entry,6)}};pipeline=Own(device.CreateComputePipeline(&pd));}
            layout=Own(pipeline.GetBindGroupLayout(0));BindGroupEntryFFI* entries=stackalloc BindGroupEntryFFI[3];entries[0]=new(){Binding=0,Buffer=input,Size=(ulong)Math.Max(4,count*4)};entries[1]=new(){Binding=1,Buffer=output,Size=(ulong)bins*16};entries[2]=new(){Binding=2,Buffer=parameters,Size=16};var gd=new BindGroupDescriptorFFI{Layout=layout,EntryCount=3,Entries=entries};group=Own(device.CreateBindGroup(&gd));
        }finally{Release(ref layout);Release(ref shader);}
    }
    /// <summary>Validates before any write. Native queue copies source bytes during WriteBuffer.</summary>
    public void Upload(ReadOnlySpan<float> samples)
    {
        State();if(samples.Length!=count)throw new ArgumentException("Fixed sample count",nameof(samples));CpuReduction.Validate(samples,bins);
        if(count!=0)fixed(float* p=samples)queue.WriteBuffer(input,0,p,(nuint)count*4);UploadBytes+=(ulong)count*4;uploaded=true;Check();
    }
    /// <summary>Dispatches one 64-lane workgroup per bin, awaits queue completion, maps only compact results.</summary>
    public void Reduce(Span<ReductionBucket> results)
    {
        State();if(results.Length!=bins)throw new ArgumentException("Exact output bin count required",nameof(results));if(!uploaded)throw new InvalidOperationException("Upload required");
        CommandEncoderHandle encoder=default;ComputePassEncoderHandle pass=default;CommandBufferHandle command=default;
        try {
            Inject(ComputeFault.PreEncode);encoder=Own(device.CreateCommandEncoder(null));pass=Own(encoder.BeginComputePass(null));pass.SetPipeline(pipeline);pass.SetBindGroup(0,group,0,null);pass.DispatchWorkgroups((uint)bins,1,1);pass.End();encoder.CopyBufferToBuffer(output,0,readback,0,(ulong)bins*16);command=Own(encoder.Finish(null));queue.Submit(command);Inject(ComputeFault.PostSubmit);
            var future=queue.OnSubmittedWorkDone(new(){Mode=CallbackMode.WaitAnyOnly,Callback=&QueueReady,Userdata1=completion.Begin()});if(Wait(future,out _) !=(int)QueueWorkDoneStatus.Success)throw new InvalidOperationException("Queue failed");
            Inject(ComputeFault.BeforeMap);future=readback.MapAsync(MapMode.Read,0,(nuint)bins*16,new(){Mode=CallbackMode.WaitAnyOnly,Callback=&Mapped,Userdata1=completion.Begin()});if(Wait(future,out _) !=(int)MapAsyncStatus.Success)throw new InvalidOperationException("Map failed");
            try{var p=readback.GetConstMappedRange(0,(nuint)bins*16);if(p==null)throw new InvalidOperationException("Null result map");new ReadOnlySpan<ReductionBucket>(p,bins).CopyTo(results);}finally{readback.Unmap();}Check();
        }catch{faulted=true;throw;}finally{Release(ref command);Release(ref pass);Release(ref encoder);}
    }
    private void Inject(ComputeFault at){if(FaultForTest==at)throw new InvalidOperationException($"Injected {at}");}
    private void State(){if(owner!=Environment.CurrentManagedThreadId)throw new InvalidOperationException("Owner thread required");ObjectDisposedException.ThrowIf(disposed,this);if(faulted)throw new InvalidOperationException("Terminal compute fault");Check();}
    private void Check(){if(Volatile.Read(ref errors)!=errorBaseline){faulted=true;throw new InvalidOperationException("Native error; see stderr");}}
    private int Wait(Future future,out nuint result){var info=new FutureWaitInfo{Future=future};var s=instance.WaitAny(1,&info,10_000_000_000);if(s!=WaitStatus.Success||!info.Completed){faulted=true;throw new TimeoutException($"Native callback wait: {s}");}return completion.Take(out result);}
    private static T Own<T>(T h)where T:unmanaged,IWebGpuHandle<T>,IEquatable<T>{if(T.IsNull(h))throw new InvalidOperationException($"Null {typeof(T).Name}");Interlocked.Increment(ref references);return h;}
    private static void Release<T>(ref T h)where T:unmanaged,IWebGpuHandle<T>,IEquatable<T>{if(T.IsNull(h))return;var old=h;h=T.Null;T.Release(old);Interlocked.Decrement(ref references);}
    /// <summary>Releases application references. Submitted work retains native references; callback userdata owns an independent reference.</summary>
    public void Dispose(){if(disposed)return;if(owner!=Environment.CurrentManagedThreadId)throw new InvalidOperationException("Owner thread required");disposed=true;Release(ref group);Release(ref pipeline);Release(ref readback);Release(ref parameters);Release(ref output);Release(ref input);Release(ref queue);Release(ref device);Release(ref adapter);Release(ref instance);completion?.Dispose();if(ownsGate){ownsGate=false;Volatile.Write(ref active,0);}}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]private static void AdapterReady(RequestAdapterStatus s,AdapterHandle h,StringViewFFI m,void* u,void* x)=>NativeCompletion.Complete(u,(int)s,(nuint)h);
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]private static void DeviceReady(RequestDeviceStatus s,DeviceHandle h,StringViewFFI m,void* u,void* x)=>NativeCompletion.Complete(u,(int)s,(nuint)h);
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]private static void QueueReady(QueueWorkDoneStatus s,StringViewFFI m,void* u,void* x)=>NativeCompletion.Complete(u,(int)s);
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]private static void Mapped(MapAsyncStatus s,StringViewFFI m,void* u,void* x)=>NativeCompletion.Complete(u,(int)s);
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]private static void Error(DeviceHandle* d,ErrorType t,StringViewFFI m,void* u,void* x){Interlocked.Increment(ref errors);try{Console.Error.WriteLine($"Compute {t}: {Encoding.UTF8.GetString(m.AsSpan())}");}catch{}}
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]private static void Lost(DeviceHandle* d,DeviceLostReason r,StringViewFFI m,void* u,void* x){if(r is not DeviceLostReason.Destroyed and not DeviceLostReason.CallbackCancelled)Interlocked.Increment(ref errors);}
}
