using System.Diagnostics;
using System.Text.Json;
namespace ViewportForge.ReductionProbe;
internal static class Program
{
    public static int Main(string[] args)
    {
        try {
            if(args.Length==0||args.Any(x=>x is not "--check" and not "--benchmark" and not "--allow-software"))throw new ArgumentException("Usage: --check [--benchmark] [--allow-software]");
            bool native=Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS")=="1",software=args.Contains("--allow-software");
            Check(native,software);
            if(args.Contains("--benchmark")){if(!native)throw new InvalidOperationException("Benchmark requires VIEWPORTFORGE_NATIVE_GPU_TESTS=1");Benchmark(software);}
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    private static void Equal(ReadOnlySpan<ReductionBucket> a,ReadOnlySpan<ReductionBucket> b)
    {
        for(int i=0;i<a.Length;i++)if(a[i].KnownCount!=b[i].KnownCount||a[i].UnknownCount!=b[i].UnknownCount||!Same(a[i].Minimum,b[i].Minimum)||!Same(a[i].Maximum,b[i].Maximum))throw new InvalidOperationException($"Bucket {i} mismatch");
    }
    private static bool Same(float a,float b)=>float.IsNaN(a)?float.IsNaN(b):BitConverter.SingleToInt32Bits(a)==BitConverter.SingleToInt32Bits(b);
    private static void Check(bool native,bool software)
    {
        var rng=new Random(0x4A10);int cases=0;
        List<float[]> fixtures=[[],[float.NaN],[-0f,+0f],[float.NaN,-3,99,float.NaN,-100,0,2],Enumerable.Repeat(float.NaN,193).ToArray(),[float.MaxValue,float.MinValue,BitConverter.Int32BitsToSingle(1),-BitConverter.Int32BitsToSingle(1)]];
        for(int t=0;t<80;t++){var data=new float[rng.Next(0,10000)];for(int i=0;i<data.Length;i++)data[i]=rng.Next(11)==0?BitConverter.Int32BitsToSingle(unchecked((int)0xff800001)):rng.Next(-100000,100001)/128f;fixtures.Add(data);}
        foreach(var data in fixtures){int bins=cases<6?17:rng.Next(1,257);var expected=new ReductionBucket[bins];var actual=new ReductionBucket[bins];CpuReduction.Scalar(data,expected);CpuReduction.Simd(data,actual);Equal(expected,actual);
            if(native){using var gpu=new ComputeReducer(data,bins,software);gpu.Upload(data);gpu.Reduce(actual);Equal(expected,actual);gpu.Reduce(actual);Equal(expected,actual);if(cases==0)Console.WriteLine($"Adapter={gpu.AdapterDescription}; hardware={gpu.IsHardware}");}
            cases++;
        }
        for(int t=0;t<10000;t++){int n=rng.Next(CpuReduction.MaximumSamples+1),bins=rng.Next(1,4097),last=0;for(int b=0;b<=bins;b++){int exact=CpuReduction.Boundary(n,b,bins),decomposed=(n/bins)*b+((n%bins)*b)/bins;if(exact!=decomposed||exact<last||exact>n)throw new InvalidOperationException("Partition property failed");last=exact;}if(last!=n)throw new InvalidOperationException("Partition coverage failed");}
        int rejected=0;foreach(var infinity in new[]{float.PositiveInfinity,float.NegativeInfinity})try{CpuReduction.Scalar([infinity],new ReductionBucket[1]);}catch(ArgumentException){rejected++;}
        foreach(var bins in new[]{0,4097})try{CpuReduction.Validate([],bins);}catch(ArgumentOutOfRangeException){rejected++;}
        if(rejected!=4)throw new InvalidOperationException("Invalid inputs accepted");
        Console.WriteLine($"CHECK passed: {cases} scalar/SIMD fixtures; native={native}; 10000 partition properties; seed=0x4A10; negative=4. f32 only; no f64 qualification.");
    }
    private static object Measure(string name,Action action,ulong uploadBytes,int workgroups)
    {
        const int warm=30,iterations=240;for(int i=0;i<warm;i++)action();var timings=new double[iterations];long allocation=0;
        for(int i=0;i<iterations;i++){long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();action();timings[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;allocation+=GC.GetAllocatedBytesForCurrentThread()-before;}
        Array.Sort(timings);return new{name,iterations,warm,p50Ms=timings[119],p95Ms=timings[227],p99Ms=timings[237],worstMs=timings[^1],currentThreadAllocatedBytes=allocation,uploadBytesPerIteration=uploadBytes,workgroupsPerIteration=workgroups,drawsPerIteration=0};
    }
    private static void Benchmark(bool software)
    {
        var rows=new List<object>();foreach(int n in new[]{100000,1000000,10000000}){
            var input=new float[n];for(int i=0;i<n;i++)input[i]=i%997==0?float.NaN:(float)Math.Sin(i*.0001);input[n/2]=1000;input[n/3]=-1000;const int bins=4096;var expected=new ReductionBucket[bins];var actual=new ReductionBucket[bins];CpuReduction.Scalar(input,expected);
            long start=Stopwatch.GetTimestamp();using var gpu=new ComputeReducer(input,bins,software);double initializationMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds;gpu.Upload(input);gpu.Reduce(actual);Equal(expected,actual);
            rows.Add(new{n,bins,gpu.AdapterDescription,gpu.IsHardware,initializationMs,scope="f32 only; CPU includes infinity validation; full includes validation/upload, encoding, queue completion, compact result mapping/copy; resident excludes upload; no framebuffer, GPU timestamps, presentation or input latency",results=new[]{Measure("CPU scalar f32",()=>CpuReduction.Scalar(input,actual),0,0),Measure("CPU SIMD f32",()=>CpuReduction.Simd(input,actual),0,0),Measure("GPU full upload/dispatch/readback",()=>{gpu.Upload(input);gpu.Reduce(actual);},(ulong)n*4,bins),Measure("GPU resident dispatch/readback",()=>gpu.Reduce(actual),0,bins)}});
            Equal(expected,actual);Console.WriteLine($"Completed benchmark n={n}");
        }
        Console.WriteLine(JsonSerializer.Serialize(new{timestamp=DateTimeOffset.UtcNow,runtime=System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,os=System.Runtime.InteropServices.RuntimeInformation.OSDescription,rows},new JsonSerializerOptions{WriteIndented=true}));
    }
}
