using CsCheck;
using ViewportForge.ReductionProbe;
using Xunit;
namespace ViewportForge.ReductionTests;
public sealed class ReductionTests
{
    [Fact] public void Partition_has_exact_coverage_and_matches_overflow_safe_gpu_formula()
    {
        Gen.Int[0,CpuReduction.MaximumSamples].Select(Gen.Int[1,4096],(n,b)=>(n,b)).Sample(seed:"564612051130",iter:1000,threads:1,assert:pair=>{
            var(n,bins)=pair;int previous=0;for(int b=0;b<=bins;b++){int boundary=CpuReduction.Boundary(n,b,bins);Assert.Equal((n/bins)*b+((n%bins)*b)/bins,boundary);Assert.InRange(boundary,previous,n);previous=boundary;}Assert.Equal(n,previous);
        });
    }
    [Fact] public void Scalar_and_simd_match_independent_per_bucket_scan()
    {
        Gen.Int[0,5000].Sample(seed:"564612051131",iter:200,threads:1,assert:n=>{
            var rng=new Random(n);var input=new float[n];for(int i=0;i<n;i++)input[i]=i%11==0?float.NaN:rng.Next(-50000,50000)/16f;
            foreach(int bins in new[]{1,17,256}){var scalar=new ReductionBucket[bins];var simd=new ReductionBucket[bins];CpuReduction.Scalar(input,scalar);CpuReduction.Simd(input,simd);
                for(int b=0;b<bins;b++){var values=input.Skip((int)((long)n*b/bins)).Take((int)((long)n*(b+1)/bins)-(int)((long)n*b/bins)).ToArray();var known=values.Where(x=>!float.IsNaN(x)).ToArray();var expected=new ReductionBucket{Minimum=known.Length==0?float.NaN:known.Min(),Maximum=known.Length==0?float.NaN:known.Max(),KnownCount=(uint)known.Length,UnknownCount=(uint)(values.Length-known.Length)};Same(expected,scalar[b]);Same(expected,simd[b]);}
            }
        });
    }
    [Fact] public void Invalid_infinity_and_limits_are_rejected_before_native_work()
    {
        Assert.Throws<ArgumentException>(()=>new ComputeReducer([float.PositiveInfinity],1));
        Assert.Throws<ArgumentException>(()=>CpuReduction.Scalar([float.NegativeInfinity],new ReductionBucket[1]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>CpuReduction.Validate([],0));Assert.Throws<ArgumentOutOfRangeException>(()=>CpuReduction.Validate([],4097));
        Assert.Throws<ArgumentOutOfRangeException>(()=>CpuReduction.Validate(new float[CpuReduction.MaximumSamples+1],1));
        CpuReduction.Validate(new float[CpuReduction.MaximumSamples],CpuReduction.MaximumBins);
    }
    [Fact] public void All_unknown_empty_and_zero_extrema_are_explicit()
    {
        foreach(float[] data in new float[][]{[],[float.NaN,float.NaN],[-0f,+0f],[-1,99,float.NaN,-100]}){
            var a=new ReductionBucket[17];var b=new ReductionBucket[17];CpuReduction.Scalar(data,a);CpuReduction.Simd(data,b);for(int i=0;i<a.Length;i++){Same(a[i],b[i]);if(a[i].KnownCount==0){Assert.True(float.IsNaN(a[i].Minimum));Assert.True(float.IsNaN(a[i].Maximum));}else{if(a[i].Minimum==0)Assert.Equal(0,BitConverter.SingleToInt32Bits(a[i].Minimum));if(a[i].Maximum==0)Assert.Equal(0,BitConverter.SingleToInt32Bits(a[i].Maximum));}}
        }
    }
    [NativeFact] public void Native_boundaries_preserve_state_on_validation_and_disposal()
    {
        float[] input=[float.NaN,-0f,1,999,-999,float.NaN,float.MaxValue,float.MinValue,BitConverter.Int32BitsToSingle(1),-BitConverter.Int32BitsToSingle(1)];const int bins=17;var expected=new ReductionBucket[bins];var actual=new ReductionBucket[bins];CpuReduction.Scalar(input,expected);
        using var gpu=new ComputeReducer(input,bins,allowSoftware:AllowSoftware);if(!AllowSoftware)Assert.True(gpu.IsHardware);Assert.Throws<InvalidOperationException>(()=>gpu.Reduce(actual));Assert.Throws<ArgumentException>(()=>gpu.Upload([1]));gpu.Upload(input);Assert.Throws<ArgumentException>(()=>gpu.Reduce(new ReductionBucket[1]));gpu.Reduce(actual);for(int i=0;i<bins;i++)Same(expected[i],actual[i]);
        var invalid=(float[])input.Clone();invalid[0]=float.PositiveInfinity;Assert.Throws<ArgumentException>(()=>gpu.Upload(invalid));gpu.Reduce(actual);for(int i=0;i<bins;i++)Same(expected[i],actual[i]);gpu.Dispose();gpu.Dispose();Assert.Throws<ObjectDisposedException>(()=>gpu.Upload(input));Assert.Throws<ObjectDisposedException>(()=>gpu.Reduce(actual));
    }
    [NativeFact] public void Native_faults_are_terminal_and_release_application_references()
    {
        foreach(var fault in new[]{ComputeFault.PreEncode,ComputeFault.PostSubmit,ComputeFault.BeforeMap})
        {
            using(var gpu=new ComputeReducer([1,float.NaN,-3],17,allowSoftware:AllowSoftware)){gpu.Upload([1,float.NaN,-3]);gpu.FaultForTest=fault;Assert.Throws<InvalidOperationException>(()=>gpu.Reduce(new ReductionBucket[17]));gpu.FaultForTest=ComputeFault.None;Assert.Throws<InvalidOperationException>(()=>gpu.Reduce(new ReductionBucket[17]));}
            Assert.Equal(0,ComputeReducer.LiveReferences);Assert.Equal(0,ComputeReducer.NativeStates);
        }
    }
    // Software execution is explicitly admitted for differential checks, never hardware qualification.
    private static bool AllowSoftware => Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU")=="1";
    private static void Same(ReductionBucket a,ReductionBucket b){Assert.Equal(a.KnownCount,b.KnownCount);Assert.Equal(a.UnknownCount,b.UnknownCount);if(float.IsNaN(a.Minimum))Assert.True(float.IsNaN(b.Minimum));else Assert.Equal(BitConverter.SingleToInt32Bits(a.Minimum),BitConverter.SingleToInt32Bits(b.Minimum));if(float.IsNaN(a.Maximum))Assert.True(float.IsNaN(b.Maximum));else Assert.Equal(BitConverter.SingleToInt32Bits(a.Maximum),BitConverter.SingleToInt32Bits(b.Maximum));}
}
public sealed class NativeFactAttribute:FactAttribute{public NativeFactAttribute(){if(Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS")!="1")Skip="Native GPU opt-in; software requires its separate flag";}}
