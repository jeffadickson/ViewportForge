using ViewportForge.Experiments;
using Xunit;
using CsCheck;
namespace ViewportForge.Tests;
public sealed class IrregularWorkloadTests
{
    [Fact]
    public void EntireOutsidePerimeterAndExtremeCoordinatesAreEmpty()
    {
        foreach (var outside in new[] { int.MinValue, -1024, -1, 1024, int.MaxValue })
            for (var y = 0; y < 512; y++) Assert.False(IrregularWorkload.IsFilled(outside, y, 16384));
        foreach (var outside in new[] { int.MinValue, -512, -1, 512, int.MaxValue })
            for (var x = 0; x < 1024; x++) Assert.False(IrregularWorkload.IsFilled(x, outside, 16384));
    }
    [Fact]
    public void KnownPixelGeometryAndInverseOracle()
    {
        Assert.Equal(new IrregularWorkload.Instance(296f / 1024, 0, 1f / 1024, 1f / 512), IrregularWorkload.At(0));
        Assert.True(IrregularWorkload.IsFilled(296, 0, 1));
        Assert.False(IrregularWorkload.IsFilled(297, 0, 1));
        Assert.False(IrregularWorkload.IsFilled(296, 1, 1));
        Assert.False(IrregularWorkload.IsFilled(0, 0, 1));
    }
    [Theory]
    [InlineData(1)] [InlineData(129)] [InlineData(16384)]
    public void EntireRasterMatchesIndependentInverseOracle(int count)
    {
        var coverage = new bool[1024 * 512];
        for (var i = 0; i < count; i++)
        {
            var b = IrregularWorkload.At(i);
            var left = (int)(b.X * 1024); var top = (int)(b.Y * 512);
            for (var y = top; y < top + (int)(b.Height * 512); y++)
                for (var x = left; x < left + (int)(b.Width * 1024); x++)
                {
                    Assert.False(coverage[y * 1024 + x]);
                    coverage[y * 1024 + x] = true;
                }
        }
        for (var y = 0; y < 512; y++) for (var x = 0; x < 1024; x++)
            Assert.Equal(coverage[y * 1024 + x], IrregularWorkload.IsFilled(x, y, count));
    }
    [Fact]
    public void IndependentIntegerCoverageMatchesUploadedGeometry() => Gen.Int[0, 16383].Sample(i =>
    {
        var b = IrregularWorkload.At(i);
        var left = (int)(b.X * 1024); var top = (int)(b.Y * 512);
        var right = left + (int)(b.Width * 1024); var bottom = top + (int)(b.Height * 512);
        Assert.InRange(left, 0, 1023); Assert.InRange(top, 0, 511);
        Assert.InRange(right, left + 1, 1024); Assert.InRange(bottom, top + 1, 512);
        Assert.True(IrregularWorkload.IsFilled(left, top, i + 1));
        Assert.False(IrregularWorkload.IsFilled(left, top, i));
        Assert.False(IrregularWorkload.IsFilled(right, top, i + 1));
        Assert.False(IrregularWorkload.IsFilled(left, bottom, i + 1));
    }, seed: "1234567890123", iter: 10000);
    [Theory]
    [InlineData(-1)] [InlineData(16384)]
    public void RejectsInvalidIndex(int index) => Assert.Throws<ArgumentOutOfRangeException>(() => IrregularWorkload.At(index));
}
