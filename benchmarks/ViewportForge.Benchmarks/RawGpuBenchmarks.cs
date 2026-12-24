using BenchmarkDotNet.Attributes;
using ViewportForge.Experiments;

/// <summary>Explicit physical-GPU microbenchmark; never run as CPU-only CI qualification.</summary>
[MemoryDiagnoser]
[BenchmarkCategory("PhysicalGpu")]
public class RawGpuBenchmarks
{
    private RawGpuProbe probe = null!;
    /// <summary>Physical target width; height follows a 16:9 aspect ratio.</summary>
    [Params(1280, 3840)] public int Width { get; set; }
    /// <summary>Compares procedural instances with the persistent irregular instance buffer.</summary>
    [Params(false, true)] public bool Uploaded { get; set; }
    /// <summary>Requires an integrated/discrete adapter rather than accepting software fallback.</summary>
    [GlobalSetup] public void Setup() => probe = new(Width, Width * 9 / 16, 16384, requireHardware: true, uploaded: Uploaded);
    /// <summary>Includes encoding, submission and queue completion, not presentation.</summary>
    [Benchmark] public void EncodeSubmitComplete() => probe.Render();
    /// <summary>Completes submitted work and explicitly releases owned application references.</summary>
    [GlobalCleanup] public void Cleanup() => probe.Dispose();
}
