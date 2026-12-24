using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using SkiaSharp;
using ViewportForge.Text;
namespace ViewportForge.Avalonia;

/// <summary>A bounded shaped label at a physical-pixel origin; complete glyph baselines are rounded to integer pixels.</summary>
public readonly record struct TextLabel(string? Text, float X, float Y);

/// <summary>Bounded append-only monochrome glyph cache using the embedded pinned Noto Sans face.</summary>
/// <remarks>Preparation is owner-thread-only. Failed labels may warm valid cache entries.
/// Rasterization explicitly selects grayscale antialiasing; LCD/subpixel masks are excluded.
/// Masks consume capacity*4096 bytes; native white image pixels are reported separately.
/// Host font caches and native allocation overhead remain unmeasured.</remarks>
public sealed class AvaloniaGlyphCache : IDisposable
{
    /// <summary>Exact embedded face family; installed fallback faces are rejected.</summary>
    public const string FontFamilyUri = "avares://ViewportForge.Avalonia/Assets/Fonts#Noto Sans";
    private static long nextFace;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly ulong faceId = checked((ulong)Interlocked.Increment(ref nextFace));
    private readonly GlyphAtlas atlas;
    private readonly GlyphImageOwner images;
    private readonly Typeface typeface;
    private readonly IGlyphTypeface face;
    private bool disposed;
    private GlyphAtlasSnapshot? snapshot;
    private GlyphAtlasSnapshot Snapshot => snapshot is { } value && value.Count == atlas.Count ? value : snapshot = atlas.CreateSnapshot();
    /// <summary>Creates a cache with 1..256 fixed 64-square cells.</summary>
    public AvaloniaGlyphCache(int capacity = 256)
    {
        atlas = new(capacity); images = new(capacity);
        typeface = new Typeface(new FontFamily(FontFamilyUri));
        if (!FontManager.Current.TryGetGlyphTypeface(typeface, out var resolved))
            throw new NotSupportedException("Embedded Noto Sans face is unavailable");
        face = resolved;
    }
    /// <summary>Resident glyph count.</summary>
    public int Count => atlas.Count;
    /// <summary>Number of successful standalone native glyph rasterizations.</summary>
    public int RasterizedGlyphs { get; private set; }
    /// <summary>Preallocated CPU mask payload bytes, excluding native images.</summary>
    public int StorageBytes => atlas.StorageBytes;
    /// <summary>Resident native image pixel payload; excludes native allocation overhead and host font caches.</summary>
    public long NativeImageBytes => images.PayloadBytes;
    /// <summary>Shapes a bounded label and atomically publishes an immutable frame with integer physical placement.</summary>
    public TextStatus TryPrepare(string? text, int pixelSize, out SkiaTextFrame? frame)
        => TryPrepareLabels([new(text, 0, 0)], pixelSize, out frame);

    /// <summary>Atomically shapes up to 32 positioned labels, each at most 1024 UTF-16 units and at most 4096 units total.</summary>
    /// <remarks>All labels are validated before cache warming. Position magnitudes are bounded to 8192 physical pixels.
    /// A later unsupported glyph or capacity failure can still warm valid immutable cache entries.</remarks>
    public TextStatus TryPrepareLabels(ReadOnlySpan<TextLabel> labels, int pixelSize, out SkiaTextFrame? frame)
    {
        CheckOwner(); frame = null;
        if (labels.Length > 32) return TextStatus.InvalidInput;
        return TryPrepareLabelBatch(labels, pixelSize, out frame);
    }

    /// <summary>Prepares up to 1024 positioned labels for multi-lane views.
    /// Retains the aggregate 4096 UTF-16 unit and glyph limits of TryPrepareLabels.</summary>
    public TextStatus TryPrepareLabelBatch(ReadOnlySpan<TextLabel> labels, int pixelSize, out SkiaTextFrame? frame)
    {
        CheckOwner(); frame = null;
        if (labels.Length > 1024 || pixelSize is < 1 or > 64) return TextStatus.InvalidInput;
        int total = 0;
        foreach (var label in labels)
        {
            if (label.Text is not { } text || text.Length > 1024 || !ValidUtf16(text) ||
                !float.IsFinite(label.X) || !float.IsFinite(label.Y) || Math.Abs(label.X) > 8192 || Math.Abs(label.Y) > 8192)
                return TextStatus.InvalidInput;
            total += text.Length;
            if (total > 4096) return TextStatus.InvalidInput;
        }
        var placements = new List<SkiaTextFrame.Placement>();
        foreach (var label in labels)
        {
            if (label.Text!.Length == 0) continue;
            using var layout = new TextLayout(label.Text, typeface, pixelSize, Brushes.White);
            double y = label.Y;
            foreach (var line in layout.TextLines)
            {
                double x = label.X + line.Start;
                foreach (var run in line.TextRuns)
                {
                    if (run is not ShapedTextRun shaped) return TextStatus.Unsupported;
                    var original = shaped.GlyphRun;
                    if (!ReferenceEquals(original.GlyphTypeface, face)) return TextStatus.MissingGlyph;
                    double advance = 0;
                    foreach (var glyph in original.GlyphInfos)
                    {
                        if (placements.Count == 4096) return TextStatus.CapacityExceeded;
                        if (glyph.GlyphIndex == 0) return TextStatus.MissingGlyph;
                        var key = new GlyphKey(faceId, glyph.GlyphIndex, pixelSize);
                        if (!atlas.TryGet(key, out var entry))
                        {
                            if (atlas.Count == atlas.Capacity) return TextStatus.CapacityExceeded;
                            var status = Rasterize(key, out entry);
                            if (status != TextStatus.Success) return status;
                        }
                        // Avalonia Skia preserves host glyph offset signs. Snap the complete
                        // host glyph baseline, not individual advance components.
                        double px = x + original.BaselineOrigin.X + advance + glyph.GlyphOffset.X;
                        double py = y + line.Baseline - shaped.Baseline + original.BaselineOrigin.Y + glyph.GlyphOffset.Y;
                        if (!double.IsFinite(px) || !double.IsFinite(py) || Math.Abs(px) > 1_000_000 || Math.Abs(py) > 1_000_000) return TextStatus.Unsupported;
                        placements.Add(new(images.Images[entry.Index], checked((int)Math.Round(px, MidpointRounding.AwayFromZero)) + entry.BearingX,
                            checked((int)Math.Round(py, MidpointRounding.AwayFromZero)) + entry.BearingY, entry));
                        advance += glyph.GlyphAdvance;
                    }
                    x += shaped.Size.Width;
                }
                y += line.Height;
            }
        }
        frame = new(images, placements.ToArray(), Snapshot); return TextStatus.Success;
    }
    private TextStatus Rasterize(GlyphKey key, out GlyphEntry entry)
    {
        entry = default;
        using var glyph = new GlyphRun(face, key.PixelSize, ReadOnlyMemory<char>.Empty,
            new[] { new GlyphInfo(key.GlyphIndex, 0, 0, default) }, new Point(0, 0));
        // Public native ink bounds ensure the fixed scratch cannot silently crop ink.
        var bounds = glyph.InkBounds;
        if (!double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Top) || bounds.Left < -64 || bounds.Top < -64 || bounds.Right > 64 || bounds.Bottom > 64) return TextStatus.Unsupported;
        const int size = 192, baseline = 96, stride = size * 4;
        glyph.BaselineOrigin = new Point(baseline, baseline);
        using var raster = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        if (raster.Format != PixelFormat.Bgra8888 && raster.Format != PixelFormat.Rgba8888) return TextStatus.Unsupported;
        using (var context = raster.CreateDrawingContext())
        using (context.PushRenderOptions(new RenderOptions { TextRenderingMode = TextRenderingMode.Antialias }))
            context.DrawGlyphRun(Brushes.White, glyph);
        var pixels = new byte[stride * size]; Copy(raster, pixels, stride, size);
        int left = size, top = size, right = -1, bottom = -1;
        for (int row = 0; row < size; row++) for (int col = 0; col < size; col++)
            if (pixels[row * stride + col * 4 + 3] != 0) { left = Math.Min(left, col); top = Math.Min(top, row); right = Math.Max(right, col); bottom = Math.Max(bottom, row); }
        int width = right < 0 ? 0 : right - left + 1, height = bottom < 0 ? 0 : bottom - top + 1;
        if (width > 62 || height > 62 || width != 0 && (left <= 0 || top <= 0 || right >= size - 1 || bottom >= size - 1)) return TextStatus.Unsupported;
        int bx = width == 0 ? 0 : left - baseline, by = height == 0 ? 0 : top - baseline;
        if (bx is < -64 or > 64 || by is < -64 or > 64) return TextStatus.Unsupported;
        var mask = new byte[width * height];
        for (int row = 0; row < height; row++) for (int col = 0; col < width; col++) mask[row * width + col] = pixels[(top + row) * stride + (left + col) * 4 + 3];
        SKImage? image = null;
        if (width != 0)
        {
            using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
            unsafe
            {
                byte* target = (byte*)bitmap.GetPixels();
                for (int row = 0; row < height; row++) for (int col = 0; col < width; col++)
                { byte alpha = mask[row * width + col]; int at = row * bitmap.RowBytes + col * 4; target[at] = target[at + 1] = target[at + 2] = target[at + 3] = alpha; }
            }
            image = SKImage.FromBitmap(bitmap)
                ?? throw new InvalidOperationException("Native glyph image creation failed");
        }
        try
        {
            var result = atlas.TryAdd(key, width, height, bx, by, mask, out entry);
            if (result != TextStatus.Success) return result;
            images.Images[entry.Index] = image;
            image = null; // The retained image owner now owns this creation reference.
            images.PayloadBytes += width * height * 4;
            RasterizedGlyphs++;
            return TextStatus.Success;
        }
        finally { image?.Dispose(); }
    }
    private static unsafe void Copy(RenderTargetBitmap bitmap, byte[] bytes, int stride, int size)
    { fixed (byte* p = bytes) bitmap.CopyPixels(new PixelRect(0, 0, size, size), (nint)p, bytes.Length, stride); }
    private static bool ValidUtf16(string text)
    {
        for (int i = 0; i < text.Length; i++)
            if (char.IsSurrogate(text[i]) && (!char.IsHighSurrogate(text[i]) || ++i == text.Length || !char.IsLowSurrogate(text[i]))) return false;
        return true;
    }
    private void CheckOwner()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Glyph preparation and provider disposal require the creating thread");
    }
    /// <summary>Stops preparation; image disposal waits until the last retained frame is released.</summary>
    public void Dispose()
    { if (disposed) return; CheckOwner(); disposed = true; atlas.Dispose(); images.Release(); }
}
