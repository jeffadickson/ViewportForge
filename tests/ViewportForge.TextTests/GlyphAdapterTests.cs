using ViewportForge.Avalonia;
using ViewportForge.Text;
using CsCheck;
using SkiaSharp;
using Xunit;
namespace ViewportForge.Tests;

/// <summary>Runs inside the process's single native Avalonia test application.</summary>
public static class GlyphAdapterTests
{
    /// <summary>Exercises native cache contracts inside the shared desktop fixture.</summary>
    public static void RunNativeAssertions()
    {
        using (var font = global::Avalonia.Platform.AssetLoader.Open(new Uri("avares://ViewportForge.Avalonia/Assets/Fonts/NotoSans-Regular.ttf")))
            Assert.Equal("478C558EA716033CD60C03438F628DFA75694DCF6B5F6D505A2F05FD2B4F3823", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(font)));
        using (var license = new StreamReader(global::Avalonia.Platform.AssetLoader.Open(new Uri("avares://ViewportForge.Avalonia/Assets/Fonts/OFL.txt"))))
            Assert.Contains("SIL OPEN FONT LICENSE", license.ReadToEnd());
        using var cache = new AvaloniaGlyphCache();
        foreach (var fixture in new[] { "A", "Ω", "Δ", "µ", "°", "²", "e\u0301", "Force = −12.345 kN; Ω Δ µ ° ² e\u0301" })
        {
            Assert.Equal(TextStatus.Success, cache.TryPrepare(fixture, 24, out var isolated));
            using (isolated) CompareIntegerHost(isolated!, fixture, 24);
        }
        Assert.Equal(TextStatus.InvalidInput, cache.TryPrepare(null, 24, out _));
        Assert.Equal(TextStatus.InvalidInput, cache.TryPrepare("\ud800", 24, out _));
        Assert.Equal(TextStatus.InvalidInput, cache.TryPrepare("x", 0, out _));
        Assert.Equal(TextStatus.InvalidInput, cache.TryPrepare(new string('x', 1025), 24, out _));
        int beforeMalformed = cache.Count;
        CsCheck.Gen.Int[0, 1023].Sample(value =>
        {
            // Unpaired lows and a high followed by an ordinary character are always malformed.
            foreach (var invalid in new[] { new string((char)(0xdc00 + value), 1), "A" + (char)(0xd800 + value) + "B" })
            {
                Assert.Equal(TextStatus.InvalidInput, cache.TryPrepare(invalid, 24, out var rejected));
                Assert.Null(rejected); Assert.Equal(beforeMalformed, cache.Count);
            }
        }, seed: "5646120504103", iter: 1000, threads: 1);
        int beforeOversize = cache.Count;
        Assert.Equal(TextStatus.Unsupported, cache.TryPrepare("|", 64, out var oversized));
        Assert.Null(oversized); Assert.Equal(beforeOversize, cache.Count);
        Assert.Equal(TextStatus.Success, cache.TryPrepare("", 24, out var empty));
        using (empty) Assert.Equal(0, empty!.GlyphCount);
        Assert.Equal(TextStatus.MissingGlyph, cache.TryPrepare("\U0010ffff", 24, out var missing));
        Assert.Null(missing);
        Assert.Equal(TextStatus.Success, cache.TryPrepare("Force = −12.345 kN; Ω Δ µ ° ² e\u0301", 24, out var frame));
        using (frame)
        {
            CompareIntegerHost(frame!, "Force = −12.345 kN; Ω Δ µ ° ² e\u0301", 24);
            int cold = cache.RasterizedGlyphs;
            for (int i = 0; i < 20; i++)
            {
                Assert.Equal(TextStatus.Success, cache.TryPrepare("Force = −12.345 kN; Ω Δ µ ° ² e\u0301", 24, out var warm));
                warm!.Dispose();
            }
            Assert.Equal(cold, cache.RasterizedGlyphs);
            using var retained = frame!.Retain();
            Assert.True(cache.NativeImageBytes > 0);
            using var bitmap = new SKBitmap(800, 100);
            using var canvas = new SKCanvas(bitmap);
            using var paint = new SKPaint { Color = SKColors.White };
            canvas.Clear(SKColors.Transparent);
            retained.Draw(canvas, paint, 5, 5);
            Assert.Contains(bitmap.Pixels, p => p.Alpha != 0);
            var before = bitmap.Bytes;
            cache.Dispose(); frame.Dispose();
            canvas.Clear(SKColors.Transparent);
            retained.Draw(canvas, paint, 5, 5);
            Assert.Equal(before, bitmap.Bytes);
            canvas.Clear(SKColors.Transparent);
            canvas.ClipRect(new SKRect(0, 0, 10, 100));
            retained.Draw(canvas, paint, 5, 5);
            for (int y = 0; y < 100; y++) for (int x = 10; x < 800; x++) Assert.Equal(0, bitmap.GetPixel(x, y).Alpha);
            Assert.Throws<ObjectDisposedException>(() => cache.TryPrepare("x", 24, out _));
            Assert.True(cache.NativeImageBytes > 0);
            retained.Dispose(); Assert.Equal(0, cache.NativeImageBytes);
            Assert.Throws<ObjectDisposedException>(() => retained.Retain());
            Assert.Throws<ObjectDisposedException>(() => retained.Draw(canvas, paint));
        }
        using var tiny = new AvaloniaGlyphCache(1);
        Assert.Equal(TextStatus.Success, tiny.TryPrepare("A", 24, out var first));
        first!.Dispose();
        Assert.Equal(TextStatus.CapacityExceeded, tiny.TryPrepare("AB", 24, out var partial));
        Assert.Null(partial); Assert.Equal(1, tiny.Count);
        // Control publication owns an independent lease, even before a compositor frame exists.
        using (var owner = new AvaloniaGlyphCache())
        using (var viewport = new EngineeringViewport(new ViewportForge.Interaction.ViewportController([], new(default, 1))))
        {
            Assert.Equal(TextStatus.Success, owner.TryPrepare("Ω", 24, out var annotation));
            viewport.SetTextFrame(annotation);
            annotation!.Dispose(); owner.Dispose();
            Assert.True(owner.NativeImageBytes > 0);
            Exception? foreignDisposal = null;
            var foreign = new Thread(() =>
            {
                try { viewport.Dispose(); }
                catch (Exception exception) { foreignDisposal = exception; }
            });
            foreign.Start(); Assert.True(foreign.Join(TimeSpan.FromSeconds(10)));
            Assert.IsType<InvalidOperationException>(foreignDisposal);
            Assert.True(owner.NativeImageBytes > 0);
            viewport.SetTextFrame(null);
            Assert.Equal(0, owner.NativeImageBytes);
        }
        // Immutable image readers may run on the compositor thread after UI ownership retires.
        using (var owner = new AvaloniaGlyphCache())
        {
            Assert.Equal(TextStatus.Success, owner.TryPrepare("A", 24, out var annotation));
            var reader = annotation!.Retain();
            annotation.Dispose(); owner.Dispose();
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using (reader)
                    using (var bitmap = new SKBitmap(64, 64))
                    using (var canvas = new SKCanvas(bitmap))
                    using (var paint = new SKPaint())
                    {
                        canvas.Clear(SKColors.Transparent);
                        reader.Draw(canvas, paint);
                        Assert.Contains(bitmap.Pixels, pixel => pixel.Alpha != 0);
                        Assert.Contains(bitmap.Pixels, pixel => pixel.Alpha != 0 && pixel.Red > 250 && pixel.Green > 250 && pixel.Blue > 250);
                        var before = bitmap.Bytes;
                        Assert.Throws<ArgumentOutOfRangeException>(() => reader.Draw(canvas, paint, float.NaN));
                        Assert.Equal(before, bitmap.Bytes);
                    }
                }
                catch (Exception exception) { failure = exception; }
            });
            thread.Start(); Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
            Assert.Null(failure); Assert.Equal(0, owner.NativeImageBytes);
        }
        Assert.Equal(TextStatus.Success, tiny.TryPrepare("A", 24, out var capacityHit)); capacityHit!.Dispose();
        Assert.Equal(TextStatus.MissingGlyph, tiny.TryPrepare("漢", 24, out var fallback)); Assert.Null(fallback);
        var wrongThread = Task.Run(() => Assert.Throws<InvalidOperationException>(() => tiny.TryPrepare("A", 24, out _)));
        wrongThread.GetAwaiter().GetResult();
        Console.WriteLine("glyph adapter: malformed, empty, missing, engineering/combining, 20 warm preparations, retained disposal, local clip, saturation assertions passed");
    }
    private static void CompareIntegerHost(SkiaTextFrame frame, string text, int size)
    {
        const int width = 800, height = 100, stride = width * 4;
        using var host = new global::Avalonia.Media.Imaging.RenderTargetBitmap(new global::Avalonia.PixelSize(width, height), new global::Avalonia.Vector(96, 96));
        using var layout = new global::Avalonia.Media.TextFormatting.TextLayout(text,
            new global::Avalonia.Media.Typeface(new global::Avalonia.Media.FontFamily(AvaloniaGlyphCache.FontFamilyUri)), size, global::Avalonia.Media.Brushes.White);
        using (var context = host.CreateDrawingContext())
        using (context.PushRenderOptions(new global::Avalonia.Media.RenderOptions { TextRenderingMode = global::Avalonia.Media.TextRenderingMode.Antialias }))
        {
            double y = 5;
            foreach (var line in layout.TextLines)
            {
                double x = 5 + line.Start;
                foreach (var run in line.TextRuns)
                {
                    var shaped = Assert.IsType<global::Avalonia.Media.TextFormatting.ShapedTextRun>(run);
                    var original = shaped.GlyphRun;
                    double advance = 0;
                    foreach (var info in original.GlyphInfos)
                    {
                        // Independently render the integer-baseline host glyph, including
                        // original host offsets. Fractional whole-label equality is excluded.
                        double px = Math.Round(x + original.BaselineOrigin.X + advance + info.GlyphOffset.X, MidpointRounding.AwayFromZero);
                        double py = Math.Round(y + line.Baseline - shaped.Baseline + original.BaselineOrigin.Y + info.GlyphOffset.Y, MidpointRounding.AwayFromZero);
                        using var single = new global::Avalonia.Media.GlyphRun(original.GlyphTypeface, size,
                            ReadOnlyMemory<char>.Empty, new[] { new global::Avalonia.Media.TextFormatting.GlyphInfo(info.GlyphIndex, 0, 0, default) }, new global::Avalonia.Point(px, py));
                        context.DrawGlyphRun(global::Avalonia.Media.Brushes.White, single);
                        advance += info.GlyphAdvance;
                    }
                    x += shaped.Size.Width;
                }
                y += line.Height;
            }
        }
        byte[] hostPixels = new byte[stride * height];
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(hostPixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { host.CopyPixels(new global::Avalonia.PixelRect(0, 0, width, height), pin.AddrOfPinnedObject(), hostPixels.Length, stride); }
        finally { pin.Free(); }
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = SKColors.White };
        canvas.Clear(SKColors.Transparent); frame.Draw(canvas, paint, 5, 5);
        for (int row = 0; row < height; row++) for (int col = 0; col < width; col++)
            Assert.True(hostPixels[row * stride + col * 4 + 3] == bitmap.GetPixel(col, row).Alpha, $"fixture {text}; pixel {col},{row}: host={hostPixels[row * stride + col * 4 + 3]}, cache={bitmap.GetPixel(col, row).Alpha}");
    }
}
