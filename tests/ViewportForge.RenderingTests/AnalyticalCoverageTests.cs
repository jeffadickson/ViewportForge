using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Reference;
using ViewportForge.Rendering;
using Xunit;

public class AnalyticalCoverageTests
{
    [Fact] public void ObliqueStrokeCapsCircleAndRectangleCornersHaveAnalyticalCoverage()
    {
        using var renderer = new ReferenceBackend(10, 10);
        var clip = new Vector4(0, 0, 10, 10);
        byte Alpha(int x, int y) => renderer.Pixels[(y * 10 + x) * 4 + 3];
        Assert.Equal(RenderStatus.Success, renderer.TryRender([Primitive.Line(2, 2, 6, 6, 2, Vector4.One, clip)], Vector4.Zero, out _));
        // A 45-degree stroke has perpendicular distances 1/sqrt(2) and sqrt(2).
        // Its radius is 1: round(255*(1.5-distance)) gives 202 and 22 respectively.
        Assert.Equal(255, Alpha(2, 2)); Assert.Equal(202, Alpha(2, 3)); Assert.Equal(22, Alpha(2, 4));
        Assert.Equal(202, Alpha(1, 1)); Assert.Equal(202, Alpha(6, 6)); Assert.Equal(0, Alpha(7, 7));
        renderer.TryRender([Primitive.Circle(4, 4, 2, Vector4.One, clip)], Vector4.Zero, out _);
        // Radius 2; independent radial distances sqrt(2.5), sqrt(4.5), sqrt(6.5).
        Assert.Equal(255, Alpha(4, 4)); Assert.Equal(234, Alpha(5, 4)); Assert.Equal(97, Alpha(5, 5)); Assert.Equal(0, Alpha(6, 4));
        renderer.TryRender([Primitive.Rectangle(2.75f, 2.75f, 3, 3, Vector4.One, clip)], Vector4.Zero, out _);
        // Outside corner distance sqrt(1/8); outside edge distance1/4; inside edge -1/4.
        Assert.Equal(37, Alpha(2, 2)); Assert.Equal(64, Alpha(3, 2)); Assert.Equal(191, Alpha(5, 5));
    }
}
