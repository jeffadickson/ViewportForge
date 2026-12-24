using CsCheck;
using ViewportForge.Core;
using ViewportForge.Interaction;
using Xunit;

namespace ViewportForge.InteractionTests;

/// <summary>Seeded finite campaigns against independent integer and validation oracles.</summary>
public sealed class PropertyTests
{
    [Fact]
    public void PanHistoryMatchesIntegerReference() => Gen.Int[-10000, 10000].Sample(delta =>
    {
        var c = new ViewportController([], new(new(1e12, -1e12), 2));
        var initial = c.Camera;
        Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Pan, new(delta, -delta))));
        Assert.Equal(1e12 - delta / 2d, c.Camera.Origin.X);
        Assert.Equal(-1e12 + delta / 2d, c.Camera.Origin.Y);
        if (delta == 0) return; // A no-op deliberately does not create history.
        c.Execute(new(ViewportAction.Undo, default)); Assert.Equal(initial, c.Camera);
        c.Execute(new(ViewportAction.Redo, default));
        Assert.Equal(1e12 - delta / 2d, c.Camera.Origin.X);
    }, seed: "5646120403001", iter: 5000);

    [Fact]
    public void HitTestingMatchesIntegerHalfOpenOracle() => Gen.Int[-200, 200].Sample(x =>
    {
        var c = new ViewportController([new(3, 1e12 + 10, 1e12 + 10, 80, 80), new(7, 1e12 + 50, 1e12 + 50, 50, 50)], new(new(1e12, 1e12), 2));
        var expected = x >= 100 && x < 200 ? 7 : x >= 20 && x < 180 ? 3 : -1;
        Assert.Equal(expected, c.HitTest(new(x, x)));
    }, seed: "5646120403002", iter: 5000);

    [Fact]
    public void RawFloatZoomFuzzPreservesStateOnRejectedInput() => Gen.Int.Sample(bits =>
    {
        double factor = BitConverter.Int32BitsToSingle(bits);
        var c = new ViewportController([], new(default, 1));
        var result = c.Execute(new(ViewportAction.Zoom, default, factor));
        if (!double.IsFinite(factor) || factor <= 0)
        {
            Assert.Equal(ViewportOutcome.InvalidInput, result);
            Assert.Equal(0UL, c.Revision); Assert.Equal(new Camera2D(default, 1), c.Camera);
        }
        else
        {
            Assert.Equal(ViewportOutcome.Success, result);
            Assert.Equal(factor, c.Camera.Scale);
            var data = new Primitive[8192]; Assert.True(c.TryWritePrimitives(data, out var count));
            for (int i = 0; i < count; i++) Assert.True(data[i].IsValid);
        }
    }, seed: "5646120403003", iter: 10000);
}
