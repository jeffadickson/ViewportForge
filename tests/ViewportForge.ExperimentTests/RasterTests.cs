using SkiaSharp;
using Xunit;
using CsCheck;
using ViewportForge.Experiments;
namespace ViewportForge.Tests;

public sealed class RasterTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(129)]
    [InlineData(16384)]
    public void UploadedEquivalentSkiaPixelsMatchIntegerOracle(int count)
    {
        using var bitmap = new SKBitmap(1024, 512, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = new SKColor(26, 230, 153), IsAntialias = false };
        SkiaWorkload.Draw(canvas, paint, 1024, 512, count, SkiaWorkload.PrepareInstances());
        for (var y = 0; y < 512; y++) for (var x = 0; x < 1024; x++)
            Assert.Equal(IrregularWorkload.IsFilled(x, y, count) ? new SKColor(26, 230, 153) : new SKColor(5, 8, 10), bitmap.GetPixel(x, y));
    }
    // At this exact resolution the binary-fraction workload has an integer pixel oracle:
    // the first row is full, and the next stripe contains only eight pixels. This does not reuse Workload.At.
    [Fact]
    public void PartialRasterMatchesIndependentIntegerReference()
    {
        using var bitmap = new SKBitmap(1024, 512, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = new SKColor(26, 230, 153), IsAntialias = false };
        SkiaWorkload.Draw(canvas, paint, 1024, 512, 129);
        for (var y = 0; y < 512; y++) for (var x = 0; x < 1024; x++)
            Assert.Equal((y == 0 || (y == 4 && x < 8)) ? new SKColor(26, 230, 153) : new SKColor(5, 8, 10), bitmap.GetPixel(x, y));
    }
    [Fact]
    public void MalformedIntegerFuzzRejectsBeforeNativeCalls() => Gen.Int.Sample(i =>
    {
        if (i < 1 || i > 16384) Assert.Throws<ArgumentOutOfRangeException>(() => Workload.Validate(i, 512, 1));
        else Workload.Validate(i, 512, 1);
    }, seed: "1234567890123", iter: 10000);
}
