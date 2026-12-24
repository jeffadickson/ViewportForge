using SkiaSharp;
namespace ViewportForge.Experiments;
/// <summary>Equivalent normalized rectangles, CPU/Skia baseline. No per-frame geometry allocation.</summary>
public static class SkiaWorkload
{
    /// <summary>Draws the requested deterministic primitive set into the supplied canvas.</summary>
    public static void Draw(SKCanvas canvas, SKPaint paint, float width, float height, int count, ReadOnlySpan<IrregularWorkload.Instance> instances = default)
    {
        canvas.Clear(new SKColor(5, 8, 10));
        for (var i = 0; i < count; i++)
        {
            if (!instances.IsEmpty)
            {
                var instance = instances[i];
                canvas.DrawRect(instance.X * width, instance.Y * height, instance.Width * width, instance.Height * height, paint);
                continue;
            }
            var b = Workload.At(i); canvas.DrawRect((float)b.X * width, (float)b.Y * height, (float)b.Width * width, (float)b.Height * height, paint);
        }
    }
    /// <summary>Prepares the full immutable uploaded workload outside measured frame loops.</summary>
    public static IrregularWorkload.Instance[] PrepareInstances()
    {
        var result = new IrregularWorkload.Instance[16384];
        for (var i = 0; i < result.Length; i++) result[i] = IrregularWorkload.At(i);
        return result;
    }
}
