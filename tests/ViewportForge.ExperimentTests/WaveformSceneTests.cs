using ViewportForge.Experiments;
using Xunit;
using SkiaSharp;
using Avalonia;

namespace ViewportForge.ExperimentTests;

public sealed class WaveformSceneTests
{
    [Fact]
    public void VisibleHalfOpenBoundsRespectAdjacentRepresentableTimesAtLargeEpoch()
    {
        using var scene = new WaveformScene(1000);
        for (var i = 0; i < 1000; i++)
        {
            var time = WaveformScene.Origin + i * WaveformScene.Delta;
            Assert.Equal(i, scene.LowerBoundSample(time));
            Assert.Equal(i, scene.LowerBoundSample(Math.BitDecrement(time)));
            Assert.Equal(i + 1, scene.LowerBoundSample(Math.BitIncrement(time)));
        }
        Assert.Equal(0, scene.LowerBoundSample(WaveformScene.Origin - 1));
        Assert.Equal(1000, scene.LowerBoundSample(WaveformScene.Origin + 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.LowerBoundSample(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.LowerBoundSample(double.PositiveInfinity));
    }
    [Fact]
    public void PinnedReferenceIsWorldStableAcrossPanAndZoom()
    {
        using var scene = new WaveformScene(1000); scene.Initialize(1000, 400); scene.Cursor(200); scene.PinReference();
        var reference = scene.ReferenceWorld; Assert.Equal(0, scene.MeasurementDelta);
        scene.Cursor(700); Assert.InRange(scene.MeasurementDelta, .4998, .5002);
        scene.Pan(100); scene.Zoom(1); Assert.Equal(reference, scene.ReferenceWorld);
        Assert.Contains("delta_t=", scene.Status);
    }
    [Fact]
    public void PublishedSkiaFrameRemainsUnchangedAfterInteractionRebuildsScene()
    {
        using var scene = new WaveformScene(1000); scene.Initialize(400, 200);
        var owner = new WaveformSkiaView(scene);
        using var published = new WaveformSkiaView.Operation(owner, new Rect(0, 0, 400, 200), scene);
        using var bitmap = new SKBitmap(400, 200); using var canvas = new SKCanvas(bitmap);
        published.Draw(canvas); var original = bitmap.Bytes;
        scene.Pan(10000); scene.Cursor(100);
        published.Draw(canvas); Assert.Equal(original, bitmap.Bytes);
        using var next = new WaveformSkiaView.Operation(owner, new Rect(0, 0, 400, 200), scene);
        next.Draw(canvas); Assert.False(original.AsSpan().SequenceEqual(bitmap.Bytes));
    }
    [Fact]
    public void HorizontalOnlyWheelDoesNotChangeVerticalZoom()
    {
        using var scene = new WaveformScene(1000); scene.Initialize(1000, 400);
        var revision = scene.Revision; var camera = scene.Camera;
        scene.Zoom(0);
        Assert.Same(camera, scene.Camera); Assert.Equal(revision, scene.Revision); Assert.Equal(0, scene.Commands);
    }
    [Fact]
    public void MillionSampleOverviewRetainsSpikesAndUnknownsWithBoundedGeometry()
    {
        using var scene = new WaveformScene(1_000_000);
        scene.Initialize(1000, 400);
        scene.VerifyDataQueries();
        Assert.InRange(scene.RectangleCount, 2, 1002);
        // The synthetic spike amplitude is +4 on the documented [-5,+5] axis.
        Assert.Contains(scene.DataGeometry.ToArray(), r => Math.Abs(r.Y - .1f) < 1e-6);
        Assert.Contains("unknown=", scene.Status);
        Assert.Equal(1e12 + 500, scene.Camera.Center);
    }

    [Fact]
    public void TypedOperationsPreserveCursorAnchorAndPanDirectionAtLargeEpoch()
    {
        using var scene = new WaveformScene(100_000); scene.Initialize(1000, 400);
        scene.Cursor(200); var anchor = scene.CursorWorld;
        scene.Zoom(1); Assert.InRange(Math.Abs(scene.CursorWorld - anchor), 0, .00025);
        var center = scene.Camera.Center; var scale = scene.Camera.PixelsPerUnit;
        scene.Pan(25); Assert.InRange(Math.Abs(scene.Camera.Center - (center - 25 / scale)), 0, .00025);
        Assert.Equal(3, scene.Commands);
    }

    [Fact]
    public void EmptyViewAndResizeKeepFiniteBoundedCursorGeometry()
    {
        using var scene = new WaveformScene(1000); scene.Initialize(1000, 400);
        scene.Pan(1_000_000); scene.Resize(100_000, 900); scene.Cursor(200_000);
        Assert.Equal(1, scene.RectangleCount);
        Assert.Contains("outside data", scene.Status);
        var r = scene.OverlayGeometry[0];
        Assert.True(float.IsFinite(r.X) && float.IsFinite(r.Width));
        Assert.InRange(r.X, 0, 1); Assert.InRange(r.Width, 0, 1);
    }
}
