using System.Diagnostics;
using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Reference;
using ViewportForge.Rendering;
using ViewportForge.Skia;
using ViewportForge.WebGPU;

namespace ViewportForge.Gallery;

/// <summary>Supported concrete rendering paths, without reflection-based plugin discovery.</summary>
public enum BackendKind
{
    /// <summary>Deterministic analytic CPU reference.</summary>
    Reference,
    /// <summary>Native Skia CPU raster baseline.</summary>
    Skia,
    /// <summary>Instanced WebGPU rendering and queue completion.</summary>
    WebGpu
}

/// <summary>A stable typed offscreen rendering/export operation; it does not open interactive dialogs.</summary>
public sealed record GalleryCommand(BackendKind Backend, int Width, int Height, int Count, int Frames, bool RequireHardware = false, string? ExportPath = null, bool HeavilyClipped = false)
{
    /// <summary>Stable identifier shared by the executable and direct callers.</summary>
    public const string Identifier = "viewportforge.gallery.render";
}

/// <summary>Actual CPU timings and counters; includes completion for GPU, never presentation.</summary>
public readonly record struct GalleryResult(RenderStatus Status, int Frames, double P50Milliseconds, double P95Milliseconds,
    double P99Milliseconds, double WorstMilliseconds, long AllocatedBytes, ulong DrawCalls, ulong UploadedBytes,
    ulong ResourceBytes, string TimingBoundary, string Adapter);

/// <summary>Shared command handler and deterministic visible workload over the public foundation libraries.</summary>
public static class GalleryRunner
{
    /// <summary>Validates before allocating a backend or publishing any state.</summary>
    public static RenderStatus Validate(GalleryCommand command) => command.Backend is >= BackendKind.Reference and <= BackendKind.WebGpu
        && command.Width is > 0 and <= 8192 && command.Height is > 0 and <= 8192
        && command.Count is > 0 and <= 16384 && command.Frames is > 0 and <= 10000
        ? RenderStatus.Success : RenderStatus.InvalidInput;

    /// <summary>Creates an immutable workload with large double world origins, projected before float conversion.</summary>
    public static Primitive[] CreateWorkload(int width, int height, int count, bool heavilyClipped = false)
    {
        if (Validate(new(BackendKind.Reference, width, height, count, 1)) != RenderStatus.Success) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new Primitive[count]; var camera = new Camera2D(new(1e12, -1e12), 1);
        var clip = new Vector4(0, 0, width, height);
        for (var i = 0; i < result.Length; i++)
        {
            var world = new WorldPoint(1e12 + i * 17L % Math.Max(1, width - 16), -1e12 + i * 31L % Math.Max(1, height - 16));
            var relative = camera.Project(world);
            var x = (float)relative.X; var y = (float)relative.Y;
            var color = new Vector4((i % 7 + 1) / 8f, (i % 11 + 1) / 12f, .75f, .8f);
            result[i] = heavilyClipped ? Primitive.Rectangle(0, 0, width, height, color, new(x, y, 2, 2)) : (i % 3) switch
            {
                0 => Primitive.Rectangle(x, y, 8, 5, color, clip),
                1 => Primitive.Circle(x, y, 4, color, clip),
                _ => Primitive.Line(x, y, x + 7, y + 9, 2, color, clip)
            };
        }
        return result;
    }

    /// <summary>Measures steady CPU work over completed frames; optional export is explicitly outside timing.</summary>
    public static GalleryResult Execute(GalleryCommand command)
    {
        if (Validate(command) != RenderStatus.Success) return new(RenderStatus.InvalidInput, 0, 0, 0, 0, 0, 0, 0, 0, 0, "none", "none");
        var primitives = CreateWorkload(command.Width, command.Height, command.Count, command.HeavilyClipped);
        using IRenderBackend backend = command.Backend switch
        {
            BackendKind.Reference => new ReferenceBackend(command.Width, command.Height, command.Count),
            BackendKind.Skia => new SkiaBackend(command.Width, command.Height, command.Count),
            _ => new WebGpuBackend(command.Width, command.Height, command.Count, command.RequireHardware)
        };
        var adapter = backend is WebGpuBackend gpu ? gpu.AdapterDescription : "CPU raster";
        var boundary = backend is WebGpuBackend ? "CPU-encode-submit-queue-completion" : "CPU-raster";
        var clear = new Vector4(.02f, .03f, .04f, 1);
        RenderStatus Frame()
        {
            var status = backend.TryRender(primitives, clear, out _);
            return status == RenderStatus.Success ? backend.WaitIdle(TimeSpan.FromSeconds(10)) : status;
        }
        for (var i = 0; i < 8; i++) if (Frame() != RenderStatus.Success) throw new InvalidOperationException("Warmup failed");
        var times = new double[command.Frames]; var beforeStats = backend.Statistics;
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var completed = 0; var outcome = RenderStatus.Success;
        for (; completed < times.Length; completed++)
        {
            var start = Stopwatch.GetTimestamp(); outcome = Frame();
            times[completed] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (outcome != RenderStatus.Success) break;
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        var stats = backend.Statistics; Array.Sort(times, 0, completed);
        double Percentile(double fraction) => completed == 0 ? 0 : times[Math.Clamp((int)Math.Ceiling(completed * fraction) - 1, 0, completed - 1)];
        if (outcome == RenderStatus.Success && command.ExportPath is not null)
        {
            var pixels = new byte[checked(command.Width * command.Height * 4)];
            if (backend is WebGpuBackend native)
            {
                var status = native.ReadPixels(pixels); if (status != RenderStatus.Success) throw new InvalidOperationException($"Export readback: {status}");
            }
            else if (backend is ReferenceBackend reference) reference.Pixels.CopyTo(pixels);
            else ((SkiaBackend)backend).Pixels.CopyTo(pixels);
            Export(command.ExportPath, command.Width, command.Height, pixels);
        }
        return new(outcome, completed, Percentile(.5), Percentile(.95), Percentile(.99), Percentile(1), allocated,
            stats.DrawCalls - beforeStats.DrawCalls, stats.UploadedBytes - beforeStats.UploadedBytes, stats.ResourceBytes, boundary, adapter);
    }

    // Export is an explicit diagnostic operation; normal GPU frames never read back to CPU.
    private static unsafe void Export(string path, int width, int height, ReadOnlySpan<byte> rgba)
    {
        var absolute = Path.GetFullPath(path); var parent = Path.GetDirectoryName(absolute)!;
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
        using var stream = new FileStream(absolute, FileMode.CreateNew, FileAccess.Write);
        if (string.Equals(Path.GetExtension(absolute), ".png", StringComparison.OrdinalIgnoreCase))
        {
            // Reuse the installed codec; export is diagnostic and outside all timing/allocation scopes.
            using var bitmap = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(width, height, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul));
            rgba.CopyTo(new Span<byte>((void*)bitmap.GetPixels(), checked(width * height * 4)));
            using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
            using var encoded = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            encoded.SaveTo(stream); return;
        }
        var header = System.Text.Encoding.ASCII.GetBytes(FormattableString.Invariant($"P6\n{width} {height}\n255\n")); stream.Write(header);
        Span<byte> row = stackalloc byte[width * 3];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++) { var source = (y * width + x) * 4; rgba.Slice(source, 3).CopyTo(row.Slice(x * 3, 3)); }
            stream.Write(row);
        }
    }
}
