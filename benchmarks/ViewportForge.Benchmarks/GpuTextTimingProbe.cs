using BenchmarkDotNet.Attributes;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Rendering;
using ViewportForge.Text;
using ViewportForge.WebGPU;

/// <summary>Reusable bounded mixed-batch workload. Measures host encoding, submission and queue completion, excluding presentation/readback.</summary>
public sealed class GpuTextTimingProbe : IDisposable
{
    private readonly WebGpuBackend backend;
    private readonly Primitive[] primitives = new Primitive[256];
    private readonly GlyphQuad[] glyphs;
    private readonly GlyphAtlasSnapshot snapshot;
    private readonly DrawRange[] ranges;
    /// <summary>Creates persistent resources and deterministic 8x12 monochrome test masks outside the measured interval.</summary>
    public GpuTextTimingProbe(int width, int glyphCount)
    {
        if (Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS") != "1")
            throw new InvalidOperationException("Physical GPU text timing requires VIEWPORTFORGE_NATIVE_GPU_TESTS=1.");
        if (width is not (1280 or 3840)) throw new ArgumentOutOfRangeException(nameof(width));
        if (glyphCount is not (256 or 4096)) throw new ArgumentOutOfRangeException(nameof(glyphCount));
        int height = width * 9 / 16;
        using var atlas = new GlyphAtlas();
        Span<byte> mask = stackalloc byte[96];
        for (ushort cell = 1; cell <= 16; cell++)
        {
            for (int y = 0; y < 12; y++) for (int x = 0; x < 8; x++)
                mask[y * 8 + x] = (byte)((x == 0 || x == 7 || y == 0 || y == 11) ? 96 : (x + y + cell) % 3 == 0 ? 255 : 0);
            if (atlas.TryAdd(new(1, cell, 12), 8, 12, 0, 0, mask, out _) != TextStatus.Success)
                throw new InvalidOperationException("Deterministic timing atlas preparation failed.");
        }
        snapshot = atlas.CreateSnapshot();
        glyphs = new GlyphQuad[glyphCount];
        Vector4 clip = new(0, 0, width, height);
        for (int i = 0; i < glyphCount; i++)
            glyphs[i] = GlyphQuad.Create(snapshot.GetEntry(i % 16), 4 + i % (width / 12) * 12,
                4 + i / (width / 12) * 16, new(.95f, .85f, .3f, .9f), clip);
        for (int i = 0; i < primitives.Length; i++)
            primitives[i] = Primitive.Rectangle(i % 32 * (width / 32), i / 32 * (height / 8), 12, 12, new(.1f, .5f, .9f, .4f), clip);
        ranges = [new(RenderBatchKind.Primitives, 0, 128), new(RenderBatchKind.Glyphs, 0, glyphCount), new(RenderBatchKind.Primitives, 128, 128)];
        backend = new(width, height, Math.Max(256, glyphCount), requireHardware: true);
    }
    /// <summary>Immutable adapter metadata for provenance.</summary>
    public string AdapterDescription => backend.AdapterDescription;
    /// <summary>Requested GPU payload counters; opaque driver allocations remain unmeasured.</summary>
    public RenderStatistics Statistics => backend.Statistics;
    /// <summary>Completes one ordered mixed frame; expected failures remain visible to the benchmark caller.</summary>
    public RenderStatus CompleteFrame()
    {
        var status = backend.TryRender(primitives, snapshot, glyphs, ranges, new(.02f, .03f, .04f, 1), out _);
        return status == RenderStatus.Success ? backend.WaitIdle(TimeSpan.FromSeconds(10)) : status;
    }
    /// <summary>Runs 30 warmup and 240 measured frames for each fixed target and glyph count.</summary>
    public static void Run()
    {
        foreach (int width in new[] { 1280, 3840 }) foreach (int count in new[] { 256, 4096 })
        {
            using var probe = new GpuTextTimingProbe(width, count);
            for (int i = 0; i < 30; i++) RequireSuccess(probe.CompleteFrame());
            double[] times = new double[240];
            var before = probe.Statistics;
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times.Length; i++)
            {
                long start = Stopwatch.GetTimestamp();
                RequireSuccess(probe.CompleteFrame());
                times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            var after = probe.Statistics;
            Array.Sort(times);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"GPU mixed CPU-encode+submit+queue-completion width={width}; height={width * 9 / 16}; primitives=256; glyphs={count}; warmup=30; measured=240; p50={Percentile(times, .50):F4}ms; p95={Percentile(times, .95):F4}ms; p99={Percentile(times, .99):F4}ms; worst={times[^1]:F4}ms; managed-current-thread={bytes / 240.0:F2}B/frame; uploaded={after.UploadedBytes - before.UploadedBytes}B; draws={after.DrawCalls - before.DrawCalls}; requested-GPU-payload={after.ResourceBytes}B; opaque-driver-bytes=unmeasured; source=16-synthetic-8x12-alpha-masks; shaping/readback/presentation=excluded; adapter={probe.AdapterDescription}"));
        }
    }
    private static double Percentile(double[] sorted, double percentile) => sorted[(int)Math.Ceiling(sorted.Length * percentile) - 1];
    private static void RequireSuccess(RenderStatus status)
    {
        if (status != RenderStatus.Success) throw new InvalidOperationException($"GPU timing frame failed: {status}");
    }
    /// <summary>Retires submitted work and releases creation references.</summary>
    public void Dispose() => backend.Dispose();
}

/// <summary>Optional BDN entry for the same hardware workload; timings include host work and queue completion.</summary>
[MemoryDiagnoser, BenchmarkCategory("PhysicalGpu", "GpuText")]
public class GpuTextBenchmarks
{
    private GpuTextTimingProbe probe = null!;
    /// <summary>Physical target width at 16:9.</summary>
    [Params(1280, 3840)] public int Width { get; set; }
    /// <summary>Glyph instance count, plus 256 analytic primitives.</summary>
    [Params(256, 4096)] public int GlyphCount { get; set; }
    /// <summary>Allocates fixed resources before measurement.</summary>
    [GlobalSetup] public void Setup() => probe = new(Width, GlyphCount);
    /// <summary>Measures completed mixed rendering, excluding presentation.</summary>
    [Benchmark] public RenderStatus EncodeSubmitComplete()
    {
        var status = probe.CompleteFrame();
        if (status != RenderStatus.Success) throw new InvalidOperationException($"GPU benchmark frame failed: {status}");
        return status;
    }
    /// <summary>Releases native resources.</summary>
    [GlobalCleanup] public void Cleanup() => probe.Dispose();
}
