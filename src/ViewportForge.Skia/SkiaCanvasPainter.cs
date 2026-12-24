using System.Numerics;
using SkiaSharp;
using ViewportForge.Core;
namespace ViewportForge.Skia;

/// <summary>Draws portable physical-pixel primitives directly to a borrowed Skia canvas.</summary>
public static class SkiaCanvasPainter
{
    /// <summary>Draws already validated primitives without clearing or flushing. The caller owns canvas and paint;
    /// paint state is changed and each primitive restores the canvas clip/transform. Returns native draw count.</summary>
    public static ulong Draw(SKCanvas canvas, SKPaint paint, ReadOnlySpan<Primitive> primitives)
    {
        ulong drawCalls = 0;
        foreach (ref readonly var p in primitives)
        {
            var g = p.Geometry; var c = p.Clip; int kind = (int)p.Parameters.X;
            if (c.Z == 0 || c.W == 0 || (kind != 2 && (g.Z == 0 || g.W == 0)) || (kind == 2 && p.Parameters.Y == 0)) continue;
            canvas.Save();
            // Half-open clip rectangle is evaluated without additional clip-edge antialiasing.
            // Convert the wire float32 upper-bound sum into exact pixel-center index bounds.
            var hardClip = new SKRect((float)Math.Ceiling((double)c.X - .5), (float)Math.Ceiling((double)c.Y - .5),
                (float)Math.Ceiling((double)(c.X + c.Z) - .5), (float)Math.Ceiling((double)(c.Y + c.W) - .5));
            canvas.ClipRect(hardClip, SKClipOperation.Intersect, false);
            paint.Color = Color(p.Color); paint.Style = kind == 2 ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
            if (kind == 0) canvas.DrawRect(SKRect.Create(g.X, g.Y, g.Z, g.W), paint);
            else if (kind == 1) canvas.DrawCircle(g.X + g.Z / 2, g.Y + g.W / 2, g.Z / 2, paint);
            else if (g.X == g.Z && g.Y == g.W) { paint.Style = SKPaintStyle.Fill; canvas.DrawCircle(g.X, g.Y, p.Parameters.Y / 2, paint); }
            else { paint.StrokeWidth = p.Parameters.Y; paint.StrokeCap = SKStrokeCap.Round; canvas.DrawLine(g.X, g.Y, g.Z, g.W, paint); }
            canvas.Restore(); drawCalls++;
        }
        return drawCalls;
    }
    /// <summary>Converts normalized straight RGBA to rounded byte channels.</summary>
    public static SKColor Color(Vector4 c) => new(Channel(c.X), Channel(c.Y), Channel(c.Z), Channel(c.W));
    private static byte Channel(float v) => (byte)Math.Clamp((int)MathF.Floor(v * 255 + .5f), 0, 255);
}
