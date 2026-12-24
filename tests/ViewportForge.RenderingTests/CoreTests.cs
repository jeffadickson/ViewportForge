using System.Numerics;
using System.Runtime.InteropServices;
using ViewportForge.Core;
using Xunit;
using CsCheck;

public class CoreTests
{
    [Fact] public void PrimitiveHasPortable64ByteLayoutAndRejectsMalformedInput()
    {
        Assert.Equal(64, Marshal.SizeOf<Primitive>());
        Assert.True(Primitive.Rectangle(1, 2, 3, 4, Vector4.One, new(0, 0, 100, 100)).IsValid);
        Assert.False(new Primitive(new(0, 0, -1, 2), Vector4.One, Vector4.One, Vector4.Zero).IsValid);
        Assert.False(Primitive.Line(0, 0, float.NaN, 1, 2, Vector4.One, Vector4.One).IsValid);
    }
    [Fact] public void CameraProjectsRelativeCoordinatesAndPreservesZoomAnchor()
    {
        var camera = new Camera2D(new(1e12, -1e12), 4);
        var point = new WorldPoint(1e12 + 2, -1e12 + 3);
        Assert.Equal(new WorldPoint(8, 12), camera.Project(point));
        Assert.Equal(point, camera.Unproject(camera.Project(point)));
        var anchor = new WorldPoint(17, 23);
        Assert.Equal(camera.Unproject(anchor), camera.ZoomAt(anchor, 2).Unproject(anchor));
        Assert.Equal((double)((Int128)long.MaxValue - long.MinValue), Camera2D.TimestampDifference(long.MaxValue, long.MinValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Camera2D(default, 0));
    }
    [Fact] public void BatchIsBoundedAndDoesNotPublishInvalidPrimitives()
    {
        var batch = new PrimitiveBatch(1);
        Assert.True(batch.TryAdd(Primitive.Rectangle(0, 0, 1, 1, Vector4.One, Vector4.One)));
        Assert.False(batch.TryAdd(default));
        Assert.Equal(1, batch.Count);
        batch.Clear();
        Assert.Equal(0, batch.Count);
    }
    [Fact] public void ExtremePhysicalCoordinatesAreRejectedBeforeShaderArithmetic()
    {
        Assert.False(Primitive.Line(float.MaxValue, 0, 0, 0, 1, Vector4.One, Vector4.One).IsValid);
        Assert.False(Primitive.Rectangle(0, 0, 1, 1, Vector4.One, new(float.MaxValue, 0, 0, 0)).IsValid);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Camera2D(default, double.Epsilon).ZoomAt(default, .1));
    }
    [Fact] public void RelativeCameraRoundTripsBinaryRepresentableCoordinates() => Gen.Int[-10000, 10000].Sample(value =>
    {
        var camera = new Camera2D(new(1L << 40, -(1L << 40)), 8);
        var point = new WorldPoint(camera.Origin.X + value / 8d, camera.Origin.Y - value / 8d);
        Assert.Equal(new WorldPoint(value, -value), camera.Project(point));
        Assert.Equal(point, camera.Unproject(camera.Project(point)));
    }, iter: 1000, seed: "5646120400001");
}
