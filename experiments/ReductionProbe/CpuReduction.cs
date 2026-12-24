using System.Numerics;
using System.Runtime.InteropServices;
namespace ViewportForge.ReductionProbe;
/// <summary>Compact f32 result; intervals are supplied by the exact partition, never inferred from float time.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ReductionBucket { public float Minimum, Maximum; public uint KnownCount, UnknownCount; }
/// <summary>Independent CPU f32 scan references. NaNs are unknown, infinity is invalid, extrema zero is positive.</summary>
public static class CpuReduction
{
    public const int MaximumSamples = 16_000_000, MaximumBins = 4096;
    public static void Validate(ReadOnlySpan<float> input, int bins)
    {
        if(input.Length > MaximumSamples || bins is < 1 or > MaximumBins) throw new ArgumentOutOfRangeException(nameof(bins));
        foreach(var x in input) if(float.IsInfinity(x)) throw new ArgumentException("Infinity is not an analog sample",nameof(input));
    }
    // Caller validates count/bins and supplies bin in [0,bins]; Int64 product is exact.
    internal static int Boundary(int count,int bin,int bins) => checked((int)((long)count*bin/bins));
    public static void Scalar(ReadOnlySpan<float> input,Span<ReductionBucket> output) => Reduce(input,output,false);
    public static void Simd(ReadOnlySpan<float> input,Span<ReductionBucket> output) => Reduce(input,output,true);
    private static void Reduce(ReadOnlySpan<float> input,Span<ReductionBucket> output,bool simd)
    {
        Validate(input,output.Length);
        for(int b=0;b<output.Length;b++) {
            int i=Boundary(input.Length,b,output.Length),end=Boundary(input.Length,b+1,output.Length); float lo=float.PositiveInfinity,hi=float.NegativeInfinity;uint k=0,u=0;
            var vectorLo=new Vector<float>(float.PositiveInfinity);var vectorHi=new Vector<float>(float.NegativeInfinity);
            if(simd) for(;i+Vector<float>.Count<=end;i+=Vector<float>.Count) {
                var v=new Vector<float>(input.Slice(i,Vector<float>.Count));
                var mask=Vector.Equals(v,v);
                // Select sentinels before SIMD extrema so unknown lanes cannot affect the reduction.
                var lows=Vector.ConditionalSelect(mask,v,new Vector<float>(float.PositiveInfinity));
                var highs=Vector.ConditionalSelect(mask,v,new Vector<float>(float.NegativeInfinity));
                vectorLo=Vector.Min(vectorLo,lows);vectorHi=Vector.Max(vectorHi,highs);
                var valid=(uint)Vector.Sum(Vector.ConditionalSelect(mask,new Vector<int>(1),Vector<int>.Zero));k+=valid;u+=(uint)Vector<float>.Count-valid;
            }
            if(simd)for(int lane=0;lane<Vector<float>.Count;lane++){lo=MathF.Min(lo,vectorLo[lane]);hi=MathF.Max(hi,vectorHi[lane]);}
            for(;i<end;i++){var x=input[i];if(float.IsNaN(x)){u++;continue;}lo=MathF.Min(lo,x);hi=MathF.Max(hi,x);k++;}
            output[b]=new(){Minimum=k==0?float.NaN:lo==0?0:lo,Maximum=k==0?float.NaN:hi==0?0:hi,KnownCount=k,UnknownCount=u};
        }
    }
}
