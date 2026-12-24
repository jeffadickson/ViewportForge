using Avalonia;
using BenchmarkDotNet.Attributes;
using SkiaSharp;
using System.Numerics;
using ViewportForge.Avalonia;
using ViewportForge.Core;
using ViewportForge.Rendering;
using ViewportForge.Text;
using ViewportForge.WebGPU;

/// <summary>Prepared pinned-font raster comparison; GPU operations wait for queue completion, not presentation.</summary>
/// <remarks>Shaping, mask rasterization, image creation and readback are excluded. Both paths reuse the same immutable frame.</remarks>
[MemoryDiagnoser, ShortRunJob, BenchmarkCategory("PhysicalGpu", "RealText")]
public class RealTextBenchmarks
{
    private const int Width = 3840, Height = 2160;
    private static bool initialized;
    private AvaloniaGlyphCache provider = null!;
    private SkiaTextFrame frame = null!;
    private SKSurface surface = null!;
    private SKPaint paint = null!;
    private WebGpuBackend backend = null!;
    private readonly GlyphQuad[] glyphs = new GlyphQuad[4096];
    private readonly DrawRange[] ranges = new DrawRange[1];

    /// <summary>Initializes native font support and persistent resources on the benchmark worker thread.</summary>
    [GlobalSetup]
    public void Setup()
    {
        if (Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS") != "1")
            throw new InvalidOperationException("Real text comparison requires VIEWPORTFORGE_NATIVE_GPU_TESTS=1.");
        if (!initialized)
        {
            AppBuilder.Configure<Application>().UsePlatformDetect().SetupWithoutStarting();
            initialized = true;
        }
        const string alphabet = "Force=0123456789kN ΔΩαβγ АБВГД abcdefghijklmnopqrstuvwxyz ";
        string text = string.Concat(Enumerable.Range(0, 128).Select(i => alphabet[i % alphabet.Length]));
        var labels = Enumerable.Range(0, 32).Select(i => new TextLabel(text, 8, i * 20 + 8)).ToArray();
        provider = new AvaloniaGlyphCache();
        var status = provider.TryPrepareLabels(labels, 16, out var prepared);
        if (status != TextStatus.Success || prepared is null)
            throw new InvalidOperationException($"Pinned font preparation failed: {status}");
        frame = prepared;
        if (frame.GlyphCount != 4096 || !frame.TryWriteGlyphs(glyphs, Vector4.One, new(0, 0, Width, Height), 0, 0, out int visible))
            throw new InvalidOperationException("Real text workload placement contract failed.");
        surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("CPU raster surface unavailable.");
        paint = new SKPaint { Color = SKColors.White, BlendMode = SKBlendMode.SrcOver, FilterQuality = SKFilterQuality.None, IsAntialias = false };
        backend = new WebGpuBackend(Width, Height, 4096, requireHardware: true);
        Console.WriteLine($"Real text: 3840x2160; 16px; shaped={frame.GlyphCount}; visible={visible}; masks={provider.Count}; font={AvaloniaGlyphCache.FontFamilyUri}; adapter={backend.AdapterDescription}; preparation/readback/presentation=excluded");
    }

    /// <summary>Draws cached white mask images to a premultiplied CPU raster surface over black.</summary>
    [Benchmark(Baseline = true)]
    public void SkiaCpu()
    {
        surface.Canvas.Clear(SKColors.Black);
        frame.Draw(surface.Canvas, paint);
        surface.Canvas.Flush();
    }

    /// <summary>Exports physical quads, submits one glyph batch and waits for GPU queue completion.</summary>
    [Benchmark]
    public RenderStatus WebGpuCompleted()
    {
        if (!frame.TryWriteGlyphs(glyphs, Vector4.One, new(0, 0, Width, Height), 0, 0, out int count))
            throw new InvalidOperationException("Glyph export failed.");
        ranges[0] = new(RenderBatchKind.Glyphs, 0, count);
        var status = backend.TryRender(ReadOnlySpan<Primitive>.Empty, frame.AtlasSnapshot, glyphs.AsSpan(0, count), ranges, new(0, 0, 0, 1), out _);
        if (status == RenderStatus.Success) status = backend.WaitIdle(TimeSpan.FromSeconds(10));
        if (status != RenderStatus.Success) throw new InvalidOperationException($"GPU benchmark frame failed: {status}");
        return status;
    }

    /// <summary>Releases backend and independent frame/provider references on their owner thread.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        backend?.Dispose(); paint?.Dispose(); surface?.Dispose(); frame?.Dispose(); provider?.Dispose();
    }
}
