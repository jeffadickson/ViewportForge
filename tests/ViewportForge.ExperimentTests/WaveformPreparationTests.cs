using CsCheck;
using Avalonia;
using SkiaSharp;
using ViewportForge.Experiments;
using Xunit;

namespace ViewportForge.ExperimentTests;

public sealed class WaveformPreparationTests
{
    [Fact]
    public void SampleLevelGeometryMatchesIndependentAnalyticalSignalAndMarkers()
    {
        using var scene = new WaveformScene(1000); scene.Initialize(1000, 400); scene.TryPrepareFrame();
        Assert.Equal(900, scene.DataGeometry.Length);
        for (var i = 100; i < 1000; i++)
        {
            var expected = Math.Sin(i * .002) + .25 * Math.Sin(i * .071);
            var rectangle = scene.DataGeometry[i - 100];
            Assert.InRange(Math.Abs(rectangle.X - i / 1000.0), 0, .0002);
            Assert.InRange(Math.Abs(rectangle.Y - (5 - expected) / 10), 0, 1e-6);
            Assert.InRange(rectangle.Width, .001f, .0012f);
            Assert.Equal(.0025f, rectangle.Height);
        }
        Assert.Equal(2, scene.OverlayGeometry.Length);
        Assert.Equal(.5f, scene.OverlayGeometry[0].X); Assert.Equal(.001f, scene.OverlayGeometry[0].Width);
        Assert.Equal(0, scene.OverlayGeometry[1].X); Assert.Equal(.002f, scene.OverlayGeometry[1].Width);
        scene.Cursor(200); scene.PinReference(); scene.TryPrepareFrame();
        Assert.Equal(2, scene.Commands); Assert.Equal(2, scene.OverlayRevision); Assert.Equal(1, scene.DataRevision);
        // At epoch 1e12, the represented pinned timestamp has an approximately 0.000122 s ULP.
        Assert.InRange(Math.Abs(.2 - scene.OverlayGeometry[1].X), 0, .0001);
        Assert.Contains("y=", scene.Status); Assert.DoesNotContain("outside data", scene.Status); Assert.DoesNotContain("unknown (NaN)", scene.Status);
    }

    [Fact]
    public void ZoomDirectionsResizeNotificationsAndRetirementEnforceInputContract()
    {
        var scene = new WaveformScene(1000);
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.Initialize(0, 400));
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.Initialize(400, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.Initialize(double.NaN, 400));
        scene.Initialize(400, 200); scene.TryPrepareFrame(); var signals = 0; var publications = 0;
        scene.Invalidated += () => signals++; scene.Changed += () => publications++;
        var scale = scene.Camera.PixelsPerUnit;
        scene.Zoom(1); Assert.Equal(scale * 1.25, scene.Camera.PixelsPerUnit); scene.TryPrepareFrame();
        scene.Zoom(-1); Assert.Equal(scale, scene.Camera.PixelsPerUnit); scene.TryPrepareFrame();
        scene.Resize(800, 300); scene.TryPrepareFrame(); Assert.Equal(800, scene.ViewWidth); Assert.Equal(300, scene.ViewHeight);
        Assert.Equal(3, signals); Assert.Equal(3, publications); Assert.Equal(4, scene.DataRevision);
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.Resize(400, double.NaN));
        scene.Dispose();
        Assert.Throws<ObjectDisposedException>(() => scene.Pan(1));
        Assert.Throws<ObjectDisposedException>(() => scene.Zoom(1));
        Assert.Throws<ObjectDisposedException>(() => scene.PinReference());
        Assert.Throws<ObjectDisposedException>(() => scene.Resize(1, 1));
        Assert.Throws<ObjectDisposedException>(() => scene.Initialize(1, 1));
        Assert.Throws<ObjectDisposedException>(() => scene.TryPrepareFrame());
        Assert.Equal(0, scene.BuffersOutstanding);
    }
    [Fact]
    public void SkiaFramePreservesSurroundingControlsOutsideViewportClip()
    {
        using var scene = new WaveformScene(1000); scene.Initialize(400, 200);
        using var operation = new WaveformSkiaView.Operation(new WaveformSkiaView(scene), new Rect(0, 0, 400, 200), scene);
        using var bitmap = new SKBitmap(450, 300); using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White); canvas.Translate(20, 50);
        operation.Draw(canvas);
        Assert.Equal(SKColors.White, bitmap.GetPixel(0, 0));
        Assert.Equal(SKColors.White, bitmap.GetPixel(449, 299));
        Assert.NotEqual(SKColors.White, bitmap.GetPixel(200, 150));
    }
    [Fact]
    public void RandomBurstsMatchImmediateCameraWithoutRepeatedReduction() => CsCheck.Gen.Int[-20, 20].Array[1, 80].Sample(commands =>
    {
        using var scene = new WaveformScene(1000); scene.Initialize(400, 200); scene.TryPrepareFrame();
        var expected = scene.Camera; var queries = scene.EnvelopeQueries;
        foreach (var pixels in commands)
        {
            expected = expected.Apply(new ViewportForge.Engineering.PanCommand(pixels));
            scene.Pan(pixels); scene.Cursor(Math.Abs(pixels));
        }
        Assert.Equal(queries, scene.EnvelopeQueries); Assert.True(scene.TryPrepareFrame());
        Assert.Equal(expected.Center, scene.PublishedCamera.Center);
        Assert.InRange(scene.EnvelopeQueries - queries, 0, 1);
    }, iter: 200, seed: "1234567890123");

    [Fact]
    public async Task ConsumerReleaseRacingProducerRetirementReturnsEveryRentOnce()
    {
        for (var i = 0; i < 100; i++)
        {
            var pool = new WaveformGeometryPool(); var slot = pool.TryAcquire()!; slot.Retain();
            using var start = new ManualResetEventSlim();
            var consumer = Task.Run(() => { start.Wait(); slot.Release(); });
            start.Set(); pool.Dispose(); slot.Release(); await consumer;
            Assert.Equal(0, pool.Outstanding); pool.Dispose(); Assert.Equal(0, pool.Outstanding);
        }
    }
    [Fact]
    public void CursorFramesNeverQueryOrReplaceWaveformGeometry()
    {
        using var scene = new WaveformScene(1_000_000); scene.Initialize(1280, 720);
        Assert.True(scene.TryPrepareFrame());
        var queries = scene.EnvelopeQueries; var data = scene.DataRevision; var overlay = scene.OverlayRevision;
        for (var i = 0; i < 100; i++) { scene.Cursor(i); Assert.True(scene.TryPrepareFrame()); }
        scene.PinReference(); scene.TryPrepareFrame();
        Assert.Equal(queries, scene.EnvelopeQueries); Assert.Equal(data, scene.DataRevision);
        Assert.True(scene.OverlayRevision > overlay);
    }

    [Fact]
    public void CameraBurstAppliesAllCommandsButPreparesOnlyLatestState()
    {
        using var scene = new WaveformScene(1_000_000); scene.Initialize(1280, 720); scene.TryPrepareFrame();
        var before = scene.EnvelopeQueries; var expected = scene.Camera;
        for (var i = 0; i < 100; i++) { expected = expected.Apply(new ViewportForge.Engineering.PanCommand(1)); scene.Pan(1); }
        Assert.Equal(before, scene.EnvelopeQueries);
        Assert.True(scene.TryPrepareFrame());
        Assert.Equal(expected.Center, scene.PublishedCamera.Center);
        Assert.Equal(before + 1, scene.EnvelopeQueries); Assert.Equal(100, scene.Commands);
    }

    [Fact]
    public void BusySlotsKeepLastCompleteFrameAndRetryLatestCameraAfterRelease()
    {
        using var scene = new WaveformScene(10000); scene.Initialize(400, 200);
        var owner = new WaveformSkiaView(scene);
        using var a = new WaveformSkiaView.Operation(owner, new Rect(0, 0, 400, 200), scene);
        scene.Pan(1); using var b = new WaveformSkiaView.Operation(owner, new Rect(0, 0, 400, 200), scene);
        scene.Pan(1); using var c = new WaveformSkiaView.Operation(owner, new Rect(0, 0, 400, 200), scene);
        var published = scene.PublishedCamera; var queries = scene.EnvelopeQueries; var signals = 0;
        scene.ResourcesAvailable += () => signals++;
        scene.Pan(2); scene.Cursor(100);
        Assert.False(scene.TryPrepareFrame()); Assert.Same(published, scene.PublishedCamera);
        Assert.Equal(queries, scene.EnvelopeQueries); Assert.Equal(3, scene.BuffersOutstanding);
        a.Dispose(); Assert.True(signals > 0);
        Assert.True(scene.TryPrepareFrame()); Assert.Equal(scene.Camera.Center, scene.PublishedCamera.Center);
        Assert.Equal(queries + 1, scene.EnvelopeQueries);
    }

    [Fact]
    public void RetiredSceneRetainsOnlyBuffersStillBorrowedByRenderer()
    {
        var scene = new WaveformScene(1000); scene.Initialize(400, 200);
        var owner = new WaveformSkiaView(scene);
        var frame = new WaveformSkiaView.Operation(owner, new Rect(0, 0, 400, 200), scene);
        using var bitmap = new SKBitmap(400, 200); using var canvas = new SKCanvas(bitmap);
        frame.Draw(canvas); var pixels = bitmap.Bytes;
        scene.Dispose(); scene.Dispose(); Assert.Equal(1, scene.BuffersOutstanding);
        frame.Draw(canvas); Assert.Equal(pixels, bitmap.Bytes);
        frame.Dispose(); frame.Dispose(); Assert.Equal(0, scene.BuffersOutstanding);
        Assert.Throws<ObjectDisposedException>(() => frame.Draw(canvas));
        Assert.Throws<ObjectDisposedException>(() => scene.Cursor(10));
    }

    [Fact]
    public void InvalidCommandsDoNotPoisonPendingOrPublishedState()
    {
        using var scene = new WaveformScene(1000); scene.Initialize(400, 200); scene.TryPrepareFrame();
        var camera = scene.Camera; var cursor = scene.CursorPixel; var commands = scene.Commands;
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.Cursor(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.Resize(double.PositiveInfinity, 200));
        Assert.Throws<ArgumentOutOfRangeException>(() => scene.Pan(double.NaN));
        Assert.Same(camera, scene.Camera); Assert.Equal(cursor, scene.CursorPixel); Assert.Equal(commands, scene.Commands);
        Assert.True(scene.TryPrepareFrame());
    }
}
