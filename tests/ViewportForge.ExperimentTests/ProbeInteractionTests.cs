using ViewportForge.Experiments;
using Xunit;
using CsCheck;
namespace ViewportForge.Tests;
public sealed class ProbeInteractionTests
{
    [Theory]
    [InlineData(0)] [InlineData(16385)] [InlineData(int.MinValue)] [InlineData(int.MaxValue)]
    public void InvalidInitialStateIsRejected(int count) => Assert.Throws<ArgumentOutOfRangeException>(() => new ProbeInteraction(count));
    [Theory]
    [InlineData(1, -1, 1)] [InlineData(16384, 1, 16384)]
    [InlineData(256, -1, 128)] [InlineData(256, 1, 384)] [InlineData(256, 0, 256)]
    public void CommandHasBoundedDocumentedEffect(int initial, int direction, int expected)
    {
        var state = new ProbeInteraction(initial);
        Assert.Equal(expected, state.Execute(new(direction)));
        Assert.Equal(expected, state.Count); Assert.Equal(1, state.Commands);
    }
    [Theory]
    [InlineData(int.MinValue)] [InlineData(-2)] [InlineData(2)] [InlineData(int.MaxValue)]
    public void InvalidCommandIsAtomic(int direction)
    {
        var state = new ProbeInteraction(256);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.Execute(new(direction)));
        Assert.Equal(256, state.Count); Assert.Equal(0, state.Commands);
    }
    [Fact]
    public void RandomValidCommandsMatchIndependentSaturatingOracle() => Gen.Int[1, 16384].Sample(initial =>
    {
        var state = new ProbeInteraction(initial);
        var expected = initial > 16256 ? 16384 : initial + 128;
        Assert.Equal(expected, state.Execute(new(1)));
        Assert.Equal(expected <= 128 ? 1 : expected - 128, state.Execute(new(-1)));
    }, seed: "1234567890123", iter: 10000);
}
