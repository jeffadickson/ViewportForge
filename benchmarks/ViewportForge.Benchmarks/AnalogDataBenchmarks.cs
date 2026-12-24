using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using ViewportForge.Data;

/// <summary>CPU-only scalar versus hardware-vectorized float64 reduction. NaN is unknown, infinities are invalid and zero extrema canonicalize to +0.</summary>
[MemoryDiagnoser]
[ShortRunJob]
public class AnalogReductionBenchmarks
{
 private double[] values = null!;
 /// <summary>Bounded arrays keep the reduction benchmark distinct from mapped 100M qualification.</summary>
 [Params(1_000_000, 10_000_000)] public int Samples { get; set; }
 /// <summary>Deterministic sine/spike/unknown data is allocated outside the measured operations.</summary>
 [GlobalSetup]
 public void Setup()
 {
  values = new double[Samples];
  for (int i = 0; i < values.Length; i++) values[i] = i % 100003 == 0 ? double.NaN : Math.Sin(i * .0001);
  values[Samples / 3] = 1e6; values[Samples / 2] = -1e6;
  if (AnalogReduction.Reduce(values, false) != AnalogReduction.Reduce(values, true)) throw new InvalidDataException("Scalar/SIMD mismatch.");
 }
 /// <summary>Finite/unknown scalar reference execution.</summary>
 [Benchmark(Baseline = true)] public AnalogBucket Scalar() => AnalogReduction.Reduce(values, false);
 /// <summary>Vector<double> execution; actual ISA and hardware acceleration are reported by the runtime.</summary>
 [Benchmark] public AnalogBucket Simd() => AnalogReduction.Reduce(values, true);
}

/// <summary>Exact CPU preparation of 4096 caller-owned bins; excludes rendering, upload, completion and presentation.</summary>
[MemoryDiagnoser]
[ShortRunJob]
public class AnalogEnvelopeBenchmarks
{
 private UniformAnalogSource source = null!;
 private AnalogEnvelopeIndex index = null!;
 private readonly AnalogBucket[] output = new AnalogBucket[4096];
 private long cursor;
 /// <summary>Copied source size; the full 100M fixture uses a separate mapped qualification tool.</summary>
 [Params(1_000_000, 10_000_000)] public int Samples { get; set; }
 /// <summary>Builds immutable summaries before measurement.</summary>
 [GlobalSetup] public void Setup()
 {
  var values = new double[Samples];
  for (int i = 0; i < values.Length; i++) values[i] = i % 100003 == 0 ? double.NaN : Math.Sin(i * .0001);
  source = new UniformAnalogSource(values, 1e-6, 1e12); index = new AnalogEnvelopeIndex(source);
 }
 /// <summary>Pans a one-eighth-dataset viewport; output is caller-owned and reused.</summary>
 [Benchmark] public int Visible4096Bins()
 {
  long length = Samples / 8; cursor = (cursor + 104729) % (Samples - length);
  return index.WriteEnvelope(cursor, cursor + length, output);
 }
 /// <summary>Invalidates the source after measurements finish.</summary>
 [GlobalCleanup] public void Cleanup() => source.Dispose();
}
