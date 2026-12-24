using BenchmarkDotNet.Attributes;
using ViewportForge.Experiments;

/// <summary>Normal scene command-to-prepared-frame path; excludes GPU and compositor work.</summary>
[MemoryDiagnoser]
public class WaveformInteractionBenchmarks
{
    private WaveformScene scene = null!;
    private int position;
    /// <summary>Underlying samples; viewport remains1280 logical pixels.</summary>
    [Params(1_000_000, 10_000_000)] public int Samples { get; set; }
    /// <summary>Initializes outside the measured cursor path.</summary>
    [GlobalSetup] public void Setup() { scene = new(Samples); scene.Initialize(1280, 720); _ = scene.RectangleCount; }
    /// <summary>Releases scene-owned buffers outside measured operations.</summary>
    [GlobalCleanup] public void Cleanup() => scene.Dispose();
    /// <summary>Moves the inspection cursor and requests current frame metadata.</summary>
    [Benchmark] public int CursorAndFrame() { scene.Cursor(++position % 1280); return scene.RectangleCount; }
}
