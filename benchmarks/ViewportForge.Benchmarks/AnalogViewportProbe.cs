using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Rendering;
using ViewportForge.Waveforms;
using ViewportForge.WebGPU;

/// <summary>Normal waveform command/geometry/backend path over an existing immutable f64 file.
/// CPU preparation and completed offscreen GPU work are separate scopes; labels/UI/presentation are excluded.</summary>
internal static class AnalogViewportProbe
{
    internal static void Run(string[] args)
    {
        if(args.Length!=2 || !File.Exists(args[1])) throw new ArgumentException("--analog-viewport-probe requires an existing raw f64 file.");
        long bytes=new FileInfo(args[1]).Length;if(bytes%8!=0 || bytes==0)throw new ArgumentException("Invalid raw f64 length.");
        using var source=new MappedAnalogSource(args[1],bytes/8,1e-6,1e12);
        var index=new AnalogEnvelopeIndex(source);
        var rows=new List<object>();
        foreach(int width in new[]{1280,3840}) foreach(bool detail in new[]{false,true})
        {
            var controller=new WaveformController(index);controller.Execute(new(ViewportAction.Resize,new(width,width*9/16)));
            if(detail) Require(controller.Execute(new(ViewportAction.Zoom,new(width/2.0,0),Math.Max(1,source.Count/128.0))));
            var output=new Primitive[32768];var times=new double[240];
            Measure(controller,output,null,new double[30],false,out _,out _);
            Measure(controller,output,null,times,false,out long allocated,out int primitiveCount);
            var cpu=Summary(times,allocated);
            Measure(controller,output,null,new double[1],true,out long control,out _);
            if(allocated!=0 || control<=0)throw new InvalidOperationException("Allocation regression/control failed.");
            object? gpu=null;
            if(Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS")=="1")
            {
                using var backend=new WebGpuBackend(width,width*9/16,32768,requireHardware:true);
                Measure(controller,output,backend,new double[30],false,out _,out _);
                var before=backend.Statistics;
                Measure(controller,output,backend,times,false,out long gpuAllocated,out _);
                var after=backend.Statistics;
                if(after.Completed-before.Completed!=240 || after.Submitted-before.Submitted!=240 || gpuAllocated!=0)throw new InvalidOperationException("GPU progress/allocation regression.");
                gpu=new{timing=Summary(times,gpuAllocated),backend.AdapterDescription,backend.IsHardware,drawCalls=after.DrawCalls-before.DrawCalls,uploadedBytes=after.UploadedBytes-before.UploadedBytes,requestedResourceBytes=after.ResourceBytes};
            }
            rows.Add(new{samples=source.Count,width,height=width*9/16,detail,primitiveCount,cpu,allocationControl=control,gpu});
        }
        Console.WriteLine(JsonSerializer.Serialize(new{runtime=Environment.Version.ToString(),utc=DateTimeOffset.UtcNow,warm=30,iterations=240,scope="Alternating one-physical-pixel pan, waveform preparation and copy; GPU adds validation/upload/encode/submit/queue completion. No glyphs, UI layout, GPU timestamps, presentation or input latency. Shared workstation contention uncontrolled. Raw and index setup excluded.",rows},new JsonSerializerOptions{WriteIndented=true}));
    }
    private static object? escaped;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Measure(WaveformController controller,Primitive[] output,WebGpuBackend? backend,double[] times,bool allocate,out long bytes,out int count)
    {
        count=0;long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<times.Length;i++)
        {
            long start=Stopwatch.GetTimestamp();
            Require(controller.Execute(new(ViewportAction.Pan,new((i&1)==0?1:-1,0))));
            if(!controller.TryWritePrimitives(output,out count))throw new InvalidOperationException("Geometry capacity exhausted.");
            if(backend is not null)
            {
                if(backend.TryRender(output.AsSpan(0,count),new Vector4(.02f,.03f,.04f,1),out _)!=RenderStatus.Success || backend.WaitIdle(TimeSpan.FromSeconds(10))!=RenderStatus.Success)
                    throw new InvalidOperationException("Completed GPU frame failed.");
            }
            if(allocate)escaped=new byte[128];
            times[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        GC.KeepAlive(escaped);
    }
    private static object Summary(double[] times,long bytes)
    {
        Array.Sort(times);return new{p50Ms=Percentile(times,.5),p95Ms=Percentile(times,.95),p99Ms=Percentile(times,.99),worstMs=times[^1],currentThreadAllocatedBytes=bytes};
    }
    private static double Percentile(double[] times,double p)=>times[(int)Math.Ceiling(times.Length*p)-1];
    private static void Require(ViewportOutcome outcome){if(outcome!=ViewportOutcome.Success)throw new InvalidOperationException(outcome.ToString());}
}
