using CsCheck;
using ViewportForge.Core;
using Xunit;

public class CameraContractTests
{
    [Fact] public void NonfiniteCoordinatesAndInvalidScalesFailInBothDimensions()
    {
        var camera = new Camera2D(new(1e12, -1e12), .3);
        foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Camera2D(new(invalid, 0), 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Camera2D(new(0, invalid), 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Project(new(invalid, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Project(new(0, invalid)));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Unproject(new(invalid, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Unproject(new(0, invalid)));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Pan(new(invalid, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Pan(new(0, invalid)));
        }
        foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1d })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Camera2D(default, invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.ZoomAt(new(.3, .7), invalid));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new Camera2D(new(double.MaxValue, 0), 1).Project(new(-double.MaxValue, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Camera2D(default, double.MaxValue).ZoomAt(default, 2));
    }

    [Fact] public void FractionalCameraPropertiesRespectRepresentableWorldSpacing() => Gen.Int[-100000, 100000].Sample(value =>
    {
        double[] scales = [.1, .3, 1.1, Math.PI, 1e-9, 1234.56789];
        double[] factors = [.3, .7, 1.25, 3.1];
        var camera = new Camera2D(new(1e12 + value / 7.3, -3.14e14 + value / 13.7), scales[Math.Abs(value) % scales.Length]);
        var anchor = new WorldPoint(Math.Abs(value) / 31.7, Math.Abs(value) / 53.9);
        var world = camera.Unproject(anchor);
        var zoom = camera.ZoomAt(anchor, factors[Math.Abs(value) % factors.Length]);
        var projected = zoom.Project(world);
        // Error budget: four representable world ULPs at origin/anchor, scaled into pixels,
        // plus 32 binary64 rounding units relative to the pixel magnitude. This is not zero-error zoom.
        static double Budget(double origin, double world, double pixel, double scale) =>
            4 * Math.Max(Math.Abs(Math.BitIncrement(origin) - origin), Math.Abs(Math.BitIncrement(world) - world)) * scale
            + 32 * Math.ScaleB(1, -52) * Math.Max(1, Math.Abs(pixel));
        Assert.InRange(Math.Abs(projected.X - anchor.X), 0, Budget(zoom.Origin.X, world.X, anchor.X, zoom.Scale));
        Assert.InRange(Math.Abs(projected.Y - anchor.Y), 0, Budget(zoom.Origin.Y, world.Y, anchor.Y, zoom.Scale));
        var delta = new WorldPoint(12.3, -7.1); var moved = camera.Pan(delta).Project(world);
        Assert.InRange(Math.Abs(moved.X - anchor.X - delta.X), 0, Budget(camera.Origin.X, world.X, anchor.X, camera.Scale));
        Assert.InRange(Math.Abs(moved.Y - anchor.Y - delta.Y), 0, Budget(camera.Origin.Y, world.Y, anchor.Y, camera.Scale));
    }, seed: "5646120400004", iter: 5000);
}
