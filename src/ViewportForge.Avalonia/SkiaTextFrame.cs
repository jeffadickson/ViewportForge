using SkiaSharp;
using System.Numerics;
using ViewportForge.Text;
using ViewportForge.Core;
namespace ViewportForge.Avalonia;

/// <summary>Independent lease over immutable physical-pixel glyph positions and white mask images.</summary>
public sealed class SkiaTextFrame : IDisposable
{
    internal readonly record struct Placement(SKImage? Image, int X, int Y, GlyphEntry Entry);
    private readonly object gate = new();
    private GlyphImageOwner? owner;
    private readonly Placement[] glyphs;
    private readonly GlyphAtlasSnapshot snapshot;
    internal SkiaTextFrame(GlyphImageOwner owner, Placement[] glyphs, GlyphAtlasSnapshot snapshot)
    { this.owner = owner; this.glyphs = glyphs; this.snapshot = snapshot; owner.Retain(); }
    /// <summary>Immutable CPU mask snapshot, usable without the producer, native font or Skia.</summary>
    public GlyphAtlasSnapshot AtlasSnapshot => snapshot;
    /// <summary>Number of shaped glyphs, including whitespace.</summary>
    public int GlyphCount => glyphs.Length;
    /// <summary>Creates another independently disposable immutable lease.</summary>
    public SkiaTextFrame Retain()
    { lock (gate) { ObjectDisposedException.ThrowIf(owner is null, this); return new(owner, glyphs, snapshot); } }
    /// <summary>Exports an ordered physical glyph batch. Rejection leaves destination untouched.</summary>
    public bool TryWriteGlyphs(Span<GlyphQuad> destination, Vector4 color, Vector4 clip, float originX, float originY, out int count)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(owner is null, this);
            count = 0;
            if (!Primitive.Rectangle(originX, originY, 0, 0, color, clip).IsValid ||
                originX != MathF.Truncate(originX) || originY != MathF.Truncate(originY)) return false;
            // Validate the complete publication before exposing any partial output.
            int required = 0;
            foreach (var glyph in glyphs)
            {
                if (!Visible(glyph, clip, originX, originY)) continue;
                var quad = GlyphQuad.Create(glyph.Entry, glyph.X + originX, glyph.Y + originY, color, clip);
                if (!quad.IsValid) return false;
                required++;
            }
            if (destination.Length < required) return false;
            foreach (var glyph in glyphs)
                if (Visible(glyph, clip, originX, originY))
                    destination[count++] = GlyphQuad.Create(glyph.Entry, glyph.X + originX, glyph.Y + originY, color, clip);
            return true;
        }
    }
    // Cull first: long offscreen labels can have physical positions outside the portable wire range.
    // Only visible instances need conversion; use the same float32 clip sums as the rendering contract.
    private static bool Visible(Placement glyph, Vector4 clip, float originX, float originY)
    {
        if (glyph.Entry.Width == 0 || clip.Z == 0 || clip.W == 0) return false;
        float x = glyph.X + originX, y = glyph.Y + originY;
        return x < clip.X + clip.Z && y < clip.Y + clip.W &&
            x + glyph.Entry.Width > clip.X && y + glyph.Entry.Height > clip.Y;
    }
    /// <summary>Draws in physical pixels. The caller owns paint, canvas, transform and clip. White image RGB is preserved; paint alpha and filters apply, but paint RGB does not tint images.</summary>
    public void Draw(SKCanvas canvas, SKPaint paint, float originX = 0, float originY = 0)
    {
        ArgumentNullException.ThrowIfNull(canvas); ArgumentNullException.ThrowIfNull(paint);
        if (!float.IsFinite(originX) || !float.IsFinite(originY)) throw new ArgumentOutOfRangeException(nameof(originX));
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(owner is null, this);
            foreach (var glyph in glyphs)
                if (glyph.Image is { } image) canvas.DrawImage(image, originX + glyph.X, originY + glyph.Y, paint);
        }
    }
    /// <inheritdoc/>
    public void Dispose() { lock (gate) { owner?.Release(); owner = null; } }
}

// The provider owns one reference. Each frame wrapper owns one more. Publication is
// append-only; the final borrower retires all images, even after provider disposal.
internal sealed class GlyphImageOwner(int capacity)
{
    private readonly object gate = new();
    internal readonly SKImage?[] Images = new SKImage?[capacity];
    private int references = 1;
    internal long PayloadBytes;
    internal void Retain() { lock (gate) { if (references == 0) throw new ObjectDisposedException(nameof(GlyphImageOwner)); references++; } }
    internal void Release()
    {
        lock (gate)
        {
            if (--references != 0) return;
            foreach (var image in Images) image?.Dispose();
            PayloadBytes = 0;
        }
    }
}
