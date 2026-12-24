using BenchmarkDotNet.Attributes;
using ViewportForge.Engineering;

/// <summary>Exact visible envelopes compared with an independent full scan at the same bin boundaries.</summary>
[MemoryDiagnoser]
public class EngineeringBenchmarks
{
    private double[] data = null!;
    private UniformWaveform waveform = null!;
    private readonly EnvelopeBucket[] reduced = new EnvelopeBucket[4096], scanned = new EnvelopeBucket[4096];
    /// <summary>Underlying samples; visible output remains4096 bins.</summary>
    [Params(1_000_000, 10_000_000)] public int Samples { get; set; }
    /// <summary>Prepares immutable data outside measured queries and checks equivalent output.</summary>
    [GlobalSetup]
    public void Setup()
    {
        data = new double[Samples];
        for (var i = 0; i < data.Length; i++) data[i] = i % 100003 == 0 ? double.NaN : Math.Sin(i * .002);
        data[513] = 99; waveform = new(data);
        Hierarchy(); FullScan();
        if (!reduced.AsSpan().SequenceEqual(scanned)) throw new InvalidOperationException("Independent envelopes differ");
        Console.WriteLine($"model-array-payload={waveform.StorageBytes}B; input-array={data.LongLength * sizeof(double)}B; bins={reduced.Length}");
    }
    /// <summary>Allocation-free hierarchical query, including exact boundary scans.</summary>
    [Benchmark] public int Hierarchy() => waveform.WriteEnvelope(0, Samples, reduced);
    /// <summary>Independent direct scan with identical half-open integer partitions and unknown semantics.</summary>
    [Benchmark(Baseline = true)]
    public int FullScan()
    {
        for (var bin = 0; bin < scanned.Length; bin++)
        {
            var start = (int)((long)bin * Samples / scanned.Length);
            var end = (int)((long)(bin + 1) * Samples / scanned.Length);
            var min = double.PositiveInfinity; var max = double.NegativeInfinity; var unknown = 0;
            for (var i = start; i < end; i++)
            {
                var value = data[i]; if (double.IsNaN(value)) { unknown++; continue; }
                if (value < min) min = value; if (value > max) max = value;
            }
            scanned[bin] = new(start, end, unknown == end - start ? double.NaN : min, unknown == end - start ? double.NaN : max, unknown);
        }
        return scanned.Length;
    }
}
