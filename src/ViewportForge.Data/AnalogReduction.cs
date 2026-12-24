using System.Numerics;
namespace ViewportForge.Data;
/// <summary>Exact scalar/SIMD min/max and unknown reduction. Zero extrema canonicalize to positive zero.</summary>
public static class AnalogReduction
{
    /// <summary>Reduces finite/NaN values; infinities are rejected. SIMD only changes execution, not semantics.</summary>
    public static AnalogBucket Reduce(ReadOnlySpan<double> samples, bool useSimd = true)
    {
        double min = double.PositiveInfinity, max = double.NegativeInfinity; long unknown = 0; int i = 0;
        if (useSimd && Vector.IsHardwareAccelerated && samples.Length >= Vector<double>.Count)
        {
            var vmin = new Vector<double>(double.PositiveInfinity); var vmax = new Vector<double>(double.NegativeInfinity); var ones = new Vector<double>(1);
            for (; i <= samples.Length - Vector<double>.Count; i += Vector<double>.Count)
            {
                var v = new Vector<double>(samples.Slice(i, Vector<double>.Count));
                if (Vector.EqualsAny(Vector.Abs(v), new Vector<double>(double.PositiveInfinity))) throw new ArgumentException("Infinite samples are invalid.", nameof(samples));
                var known = Vector.Equals(v, v);
                unknown += (long)Vector.Sum(Vector.ConditionalSelect(known, Vector<double>.Zero, ones));
                vmin = Vector.Min(vmin, Vector.ConditionalSelect(known, v, new Vector<double>(double.PositiveInfinity)));
                vmax = Vector.Max(vmax, Vector.ConditionalSelect(known, v, new Vector<double>(double.NegativeInfinity)));
            }
            for (int lane = 0; lane < Vector<double>.Count; lane++) { min = Math.Min(min, vmin[lane]); max = Math.Max(max, vmax[lane]); }
        }
        for (; i < samples.Length; i++) { double value = samples[i]; if (double.IsInfinity(value)) throw new ArgumentException("Infinite samples are invalid.", nameof(samples)); if (double.IsNaN(value)) { unknown++; continue; } min = Math.Min(min, value); max = Math.Max(max, value); }
        if (unknown == samples.Length) { min = double.NaN; max = double.NaN; }
        return new(0, samples.Length, min == 0 ? 0 : min, max == 0 ? 0 : max, unknown);
    }
}
