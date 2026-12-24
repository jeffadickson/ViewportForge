using ViewportForge.Experiments;
using Xunit;
using CsCheck;
namespace ViewportForge.Tests;

public sealed class WorkloadTests
{
    [Fact]
    public void IndependentKnownPositions()
    {
        Assert.Equal(new Workload.Bounds(0, 0, 1.0 / 128, 1.0 / 512), Workload.At(0));
        Assert.Equal(new Workload.Bounds(127.0 / 128, 127.0 / 128, 1.0 / 128, 1.0 / 512), Workload.At(16383));
    }
    [Theory]
    [InlineData(0, 10, 1)]
    [InlineData(-1, 10, 1)]
    [InlineData(10, 0, 1)]
    [InlineData(10, 10, -1)]
    [InlineData(10, 10, 0)]
    [InlineData(16385, 10, 1)]
    [InlineData(10, 16385, 1)]
    [InlineData(10, 10, 16385)]
    public void RejectsMalformedWork(int w, int h, int n) => Assert.Throws<ArgumentOutOfRangeException>(() => Workload.Validate(w, h, n));
    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(16384, 16384, 16384)]
    public void AcceptsBounds(int w, int h, int n) => Workload.Validate(w, h, n);
    [Theory]
    [InlineData(-1)]
    [InlineData(16384)]
    public void RejectsInvalidIndex(int i) => Assert.Throws<ArgumentOutOfRangeException>(() => Workload.At(i));
    // A row/column swap, missing modulus, or oversized rectangle violates these properties.
    [Fact]
    public void GeneratedInstancesStayInViewport() => Gen.Int[0, 16383].Sample(i =>
    {
        var b = Workload.At(i);
        Assert.InRange(b.X, 0, 1 - b.Width); Assert.InRange(b.Y, 0, 1 - b.Height);
        Assert.Equal((i % 128) / 128.0, b.X); Assert.Equal((i / 128) / 128.0, b.Y);
    }, seed: "1234567890123", iter: 10000);
}
