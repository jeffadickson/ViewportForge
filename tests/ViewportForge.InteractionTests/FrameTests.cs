using Avalonia;
using SkiaSharp;
using ViewportForge.Avalonia;
using ViewportForge.Core;
using ViewportForge.Interaction;
using Xunit;
namespace ViewportForge.InteractionTests;

public sealed class FrameTests
{
    [Fact]
    public void EqualRevisionsFromDifferentControllersDoNotAliasScenes()
    {
        using var pool = new ViewportFramePool();
        var first = Controller();
        var second = new ViewportController([new(2, 100, 100, 30, 30)], new(default, 1));
        Assert.True(pool.TryPrepare(first)); using var a = pool.Retain()!;
        var original = a.Primitives.ToArray();
        Assert.True(pool.TryPrepare(second)); using var b = pool.Retain()!;
        Assert.False(original.SequenceEqual(b.Primitives.ToArray()));
        Assert.Equal(original, a.Primitives.ToArray());
    }
    private static ViewportController Controller() => new([new(1, 10, 10, 20, 20)], new Camera2D(new(0, 0), 1));
    [Fact]
    public void RetainedGenerationsSaturateWithoutOverwritingAndResumeAfterRelease()
    {
        var controller = Controller(); using var pool = new ViewportFramePool();
        Assert.True(pool.TryPrepare(controller)); var a = pool.Retain()!; var original = a.Primitives.ToArray();
        controller.Execute(new(ViewportAction.Pan, new(5, 0))); Assert.True(pool.TryPrepare(controller)); using var b = pool.Retain()!;
        controller.Execute(new(ViewportAction.Pan, new(5, 0))); Assert.True(pool.TryPrepare(controller)); using var c = pool.Retain()!;
        controller.Execute(new(ViewportAction.Pan, new(5, 0))); Assert.False(pool.TryPrepare(controller));
        Assert.Equal(original, a.Primitives.ToArray()); using (var current = pool.Retain()) Assert.Equal(c.Revision, current!.Revision);
        int releases = 0; pool.ResourcesAvailable += () => releases++; a.Dispose(); Assert.Equal(1, releases); Assert.True(pool.TryPrepare(controller)); Assert.Equal(3, pool.OutstandingBuffers);
    }
    [Fact]
    public void RetirementKeepsBorrowerAliveAndDisposeIsIdempotent()
    {
        var controller = Controller(); var pool = new ViewportFramePool(); Assert.True(pool.TryPrepare(controller)); var frame = pool.Retain()!; var copy = frame.Primitives.ToArray();
        pool.Dispose(); pool.Dispose(); Assert.Null(pool.Retain()); Assert.Equal(copy, frame.Primitives.ToArray()); Assert.Equal(1, pool.OutstandingBuffers);
        frame.Dispose(); frame.Dispose(); Assert.Equal(0, pool.OutstandingBuffers); Assert.Throws<ObjectDisposedException>(() => frame.Primitives.ToArray()); Assert.Throws<ObjectDisposedException>(() => pool.TryPrepare(controller));
    }
    [Fact]
    public void UnchangedRevisionReusesPublishedSlot()
    {
        using var pool = new ViewportFramePool(); var c = Controller(); Assert.True(pool.TryPrepare(c)); using var a = pool.Retain(); Assert.True(pool.TryPrepare(c)); using var b = pool.Retain(); Assert.Equal(a!.Revision, b!.Revision); Assert.Equal(1, pool.OutstandingBuffers);
    }
    [Fact]
    public void LocalClipAndDipTransformProtectNeighboringPixels()
    {
        using var bitmap = new SKBitmap(60, 60); using var canvas = new SKCanvas(bitmap); canvas.Clear(SKColors.Magenta); canvas.Translate(10, 10); canvas.Scale(2);
        Primitive[] primitives = [Primitive.Rectangle(0, 0, 16, 16, new(0, 1, 0, 1), new(0, 0, 16, 16))];
        EngineeringViewport.DrawFrame(canvas, new Rect(0, 0, 8, 8), 2, primitives);
        Assert.Equal(SKColors.Magenta, bitmap.GetPixel(9, 15)); Assert.Equal(SKColors.Magenta, bitmap.GetPixel(26, 15)); Assert.Equal(SKColors.Lime, bitmap.GetPixel(15, 15));
        using var marker = new SKPaint { Color = SKColors.Cyan }; canvas.DrawPoint(20, 20, marker); Assert.Equal(SKColors.Cyan, bitmap.GetPixel(50, 50));
    }
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidScalingRejectsBeforeChangingCanvas(double scaling)
    {
        using var bitmap = new SKBitmap(8, 8); using var canvas = new SKCanvas(bitmap); canvas.Clear(SKColors.Magenta);
        Assert.Throws<ArgumentOutOfRangeException>(() => EngineeringViewport.DrawFrame(canvas, new Rect(0, 0, 8, 8), scaling, []));
        Assert.Equal(SKColors.Magenta, bitmap.GetPixel(4, 4));
    }
    [Fact]
    public void RepeatedDetachCannotAllocateBeyondThreeRetainedGenerations()
    {
        using var pool = new ViewportFramePool(); var controller = Controller(); var retained = new List<ViewportFramePool.Frame>();
        try
        {
            for (int i = 0; i < 3; i++)
            {
                Assert.True(pool.TryPrepare(controller)); retained.Add(pool.Retain()!);
                pool.ReleasePublication(); pool.ReleasePublication(); Assert.Null(pool.Retain());
                controller.Execute(new(ViewportAction.Pan, new(1, 0)));
            }
            var snapshots = retained.Select(f => f.Primitives.ToArray()).ToArray();
            for (int i = 0; i < 32; i++)
            {
                pool.ReleasePublication(); Assert.False(pool.TryPrepare(controller)); Assert.Equal(3, pool.OutstandingBuffers);
                for (int j = 0; j < 3; j++) Assert.Equal(snapshots[j], retained[j].Primitives.ToArray());
            }
            retained[0].Dispose(); Assert.True(pool.TryPrepare(controller)); Assert.Equal(3, pool.OutstandingBuffers);
        }
        finally { foreach (var frame in retained) frame.Dispose(); }
    }
    [Fact]
    public void SaturationPreservesPublishedScalingUntilWholeNewFrameIsAvailable()
    {
        using var pool = new ViewportFramePool(); var controller = Controller();
        Assert.True(pool.TryPrepare(controller, 1)); var first = pool.Retain()!;
        Assert.True(pool.TryPrepare(controller, 1.5)); using var second = pool.Retain()!;
        Assert.True(pool.TryPrepare(controller, 2)); using var third = pool.Retain()!;
        Assert.False(pool.TryPrepare(controller, 3)); using (var current = pool.Retain()) Assert.Equal(2, current!.Scaling);
        Assert.Equal(1, first.Scaling); Assert.Equal(1.5, second.Scaling);
        first.Dispose(); Assert.True(pool.TryPrepare(controller, 3)); using var latest = pool.Retain(); Assert.Equal(3, latest!.Scaling);
    }
}
