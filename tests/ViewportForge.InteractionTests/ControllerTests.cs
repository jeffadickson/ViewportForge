using ViewportForge.Core;
using ViewportForge.Interaction;
using Xunit;

namespace ViewportForge.InteractionTests;

public sealed class ControllerTests
{
    [Fact]
    public void PanUndoRedoAndInvalidAreAtomic()
    {
        var c = new ViewportController([], new(new(1e12, 1e12), 1));
        Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Pan, new(10, 20))));
        Assert.Equal(new WorldPoint(1e12 - 10, 1e12 - 20), c.Camera.Origin);
        var revision = c.Revision;
        Assert.Equal(ViewportOutcome.InvalidInput, c.Execute(new(ViewportAction.Zoom, default, double.NaN)));
        Assert.Equal(revision, c.Revision);
        Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Undo, default)));
        Assert.Equal(new WorldPoint(1e12, 1e12), c.Camera.Origin);
        Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Redo, default)));
        Assert.Equal(new WorldPoint(1e12 - 10, 1e12 - 20), c.Camera.Origin);
    }
    [Fact]
    public void HitsUseReversePaintOrderAndHalfOpenBounds()
    {
        var c = new ViewportController([new(1, 1e12, 1e12, 20, 20), new(2, 1e12 + 10, 1e12 + 10, 20, 20)], new(new(1e12, 1e12), 1));
        Assert.Equal(2, c.HitTest(new(15, 15))); Assert.Equal(1, c.HitTest(new(0, 0)));
        Assert.Equal(-1, c.HitTest(new(30, 20)));
    }
    [Fact]
    public void GeometryClipsBeforeConversionAndCapacityFailureDoesNotWrite()
    {
        var c = new ViewportController([new(1, -1e300, -1e300, 1e300, 1e300), new(2, 1e12, 1e12, 1e290, 1e290)], new(new(1e12, 1e12), 1));
        var data = new Primitive[8192]; Assert.True(c.TryWritePrimitives(data, out var count));
        Assert.InRange(count, 1, 8192); Assert.All(data.Take(count), p => Assert.True(p.IsValid));
        var sentinel = Primitive.Rectangle(1, 2, 3, 4, System.Numerics.Vector4.One, default);
        var small = new[] { sentinel }; Assert.False(c.TryWritePrimitives(small, out count)); Assert.Equal(0, count); Assert.Equal(sentinel, small[0]);
    }
    [Fact]
    public void HistoryIsBoundedAndResizeIsNotUndoable()
    {
        var c = new ViewportController([], new(default, 1));
        for (var i = 0; i < 40; i++) c.Execute(new(ViewportAction.Pan, new(1, 0)));
        Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Resize, new(800, 600))));
        for (var i = 0; i < 32; i++) Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Undo, default)));
        Assert.Equal(ViewportOutcome.HistoryEmpty, c.Execute(new(ViewportAction.Undo, default)));
        Assert.Equal(-8, c.Camera.Origin.X); Assert.Equal(800, c.Width);
    }
    [Fact]
    public void SceneIsCopiedAndRejectsInvalidBoundsAndDuplicateIds()
    {
        var source = new[] { new WorldRectangle(1, 0, 0, 10, 10) };
        var c = new ViewportController(source, new(default, 1)); source[0] = new(2, 0, 0, 100, 100);
        Assert.Equal(1, c.HitTest(new(1, 1))); Assert.Equal(-1, c.HitTest(new(20, 20)));
        Assert.Throws<ArgumentException>(() => new ViewportController([new(1, 0, 0, 1, 1), new(1, 2, 2, 1, 1)], new(default, 1)));
        Assert.Throws<ArgumentException>(() => new ViewportController([new(-1, 0, 0, 1, 1)], new(default, 1)));
        Assert.Throws<ArgumentException>(() => new ViewportController([new(1, 0, 0, -1, 1)], new(default, 1)));
        Assert.Throws<ArgumentException>(() => new ViewportController([new(1, double.MaxValue, 0, double.MaxValue, 1)], new(default, 1)));
        Assert.Throws<ArgumentException>(() => new ViewportController([new(1, 0, double.NaN, 1, 1)], new(default, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ViewportController(new WorldRectangle[4097], new(default, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ViewportController([], default));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ViewportController([], new(default, double.Epsilon)));
    }
    [Fact]
    public void ZoomRetainsWorldAnchorAndSelectionResetUndoRestoresState()
    {
        var c = new ViewportController([new(5, 1e12 + 10, 1e12 + 10, 40, 40)], new(new(1e12, 1e12), 2));
        var anchor = new WorldPoint(100, 200); var before = c.Camera.Unproject(anchor);
        Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Zoom, anchor, 2)));
        Assert.Equal(before, c.Camera.Unproject(anchor));
        var pixel = c.Camera.Project(new(1e12 + 20, 1e12 + 20));
        // The selected world point is outside the viewport after this anchor zoom; pan it into view.
        c.Execute(new(ViewportAction.Pan, new(200, 200)));
        pixel = c.Camera.Project(new(1e12 + 20, 1e12 + 20));
        Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Select, pixel)));
        Assert.Equal(5, c.SelectedId); var selectedCamera = c.Camera;
        Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Reset, default)));
        Assert.Equal(-1, c.SelectedId); Assert.Equal(new Camera2D(new(1e12, 1e12), 2), c.Camera);
        c.Execute(new(ViewportAction.Undo, default)); Assert.Equal(5, c.SelectedId); Assert.Equal(selectedCamera, c.Camera);
    }
    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1, -1)]
    [InlineData(8193, 1)]
    [InlineData(1, 8193)]
    [InlineData(.5, 1)]
    [InlineData(1, .5)]
    [InlineData(double.NaN, 1)]
    [InlineData(1, double.PositiveInfinity)]
    public void InvalidResizePreservesStateAndRedo(double x, double y)
    {
        var c = new ViewportController([], new(default, 1)); c.Execute(new(ViewportAction.Pan, new(10, 10))); c.Execute(new(ViewportAction.Undo, default));
        var revision = c.Revision;
        Assert.Equal(ViewportOutcome.InvalidInput, c.Execute(new(ViewportAction.Resize, new(x, y))));
        Assert.Equal(1280, c.Width); Assert.Equal(720, c.Height); Assert.Equal(revision, c.Revision);
        Assert.Equal(ViewportOutcome.Success, c.Execute(new(ViewportAction.Redo, default))); Assert.Equal(-10, c.Camera.Origin.X);
    }
    [Fact]
    public void InvalidCommandsAndUnsafeVisibleBoundsAreAtomic()
    {
        var c = new ViewportController([], new(default, 1));
        ViewportCommand[] invalid = [new((ViewportAction)999, default), new(ViewportAction.Pan, new(double.NaN, 0)), new(ViewportAction.Zoom, default, 0), new(ViewportAction.Zoom, default, -1), new(ViewportAction.Zoom, default, double.PositiveInfinity), new(ViewportAction.Zoom, default, double.Epsilon), new(ViewportAction.Select, new(0, double.NaN))];
        foreach (var command in invalid) { Assert.Equal(ViewportOutcome.InvalidInput, c.Execute(command)); Assert.Equal(0UL, c.Revision); Assert.Equal(new Camera2D(default, 1), c.Camera); }
        Assert.Equal(ViewportOutcome.HistoryEmpty, c.Execute(new(ViewportAction.Undo, default)));
        Assert.Equal(ViewportOutcome.HistoryEmpty, c.Execute(new(ViewportAction.Redo, default)));
    }
    [Fact]
    public void MaximumSceneAndDimensionsStayWithinPrimitiveBudget()
    {
        var source = Enumerable.Range(0, 4096).Select(i => new WorldRectangle(i, 0, 0, 9000, 9000)).ToArray();
        var c = new ViewportController(source, new(default, 1)); c.Execute(new(ViewportAction.Resize, new(8192, 8192))); c.Execute(new(ViewportAction.Select, new(10, 10)));
        var data = new Primitive[8192]; Assert.True(c.TryWritePrimitives(data, out var count)); Assert.InRange(count, 4100, 8192);
        Assert.All(data.Take(count), p => Assert.True(p.IsValid)); Assert.Equal(4095, c.SelectedId);
        Assert.Equal(-1, c.HitTest(new(8192, 0))); Assert.Equal(-1, c.HitTest(new(0, 8192))); Assert.Equal(-1, c.HitTest(new(-.001, 0)));
        c.Execute(new(ViewportAction.Resize, default)); Assert.True(c.TryWritePrimitives([], out count)); Assert.Equal(0, count);
    }
    [Fact]
    public void MutableOperationsRejectAnotherThread()
    {
        var c = new ViewportController([], new(default, 1)); Exception? execution = null, hit = null, geometry = null;
        var thread = new Thread(() => { try { c.Execute(new(ViewportAction.Reset, default)); } catch (Exception e) { execution = e; } try { c.HitTest(default); } catch (Exception e) { hit = e; } try { c.TryWritePrimitives([], out _); } catch (Exception e) { geometry = e; } });
        thread.Start(); thread.Join(); Assert.IsType<InvalidOperationException>(execution); Assert.IsType<InvalidOperationException>(hit); Assert.IsType<InvalidOperationException>(geometry);
    }
    [Fact]
    public void WarmedCommandsAndGeometryDoNotAllocateOnOwnerThread()
    {
        var c = new ViewportController([new(1, 0, 0, 20, 20)], new(default, 1)); var buffer = new Primitive[8192];
        for (var i = 0; i < 100; i++) { c.Execute(new(ViewportAction.Pan, new(1, 0))); c.TryWritePrimitives(buffer, out _); }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) { c.Execute(new(ViewportAction.Pan, new(1, 0))); c.TryWritePrimitives(buffer, out _); }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before; Assert.Equal(0, allocated);
    }
    [Fact]
    public void EnclosingSelectionDoesNotInventViewportBoundaryEdges()
    {
        foreach (var item in new[] { new WorldRectangle(1, -100, -100, 2000, 2000), new WorldRectangle(1, -1e300, -1e300, 2e300, 2e300) })
        {
            var c = new ViewportController([item], new(default, 1)); c.Execute(new(ViewportAction.Select, new(5, 5)));
            var buffer = new Primitive[8192]; Assert.True(c.TryWritePrimitives(buffer, out var count)); Assert.Equal(1, c.SelectedId);
            Assert.DoesNotContain(buffer.Take(count), p => p.Color == new System.Numerics.Vector4(1, .75f, .15f, 1));
        }
    }
    [Fact]
    public void SelectionClipsActualStrokeInsteadOfClippedFillBoundary()
    {
        var c = new ViewportController([new(1, -100, 10, 2000, 2000)], new(default, 1)); c.Execute(new(ViewportAction.Select, new(5, 20)));
        var buffer = new Primitive[8192]; Assert.True(c.TryWritePrimitives(buffer, out var count));
        var edges = buffer.Take(count).Where(p => p.Color == new System.Numerics.Vector4(1, .75f, .15f, 1)).ToArray();
        var edge = Assert.Single(edges); Assert.Equal(Primitive.Rectangle(0, 9, 1280, 2, edge.Color, new(0, 0, 1280, 720)), edge);
        // A stroke centered just outside the framebuffer still contributes its clipped inner half.
        c = new ViewportController([new(1, -.5, 10, 20, 20)], new(default, 1)); c.Execute(new(ViewportAction.Select, new(5, 20)));
        Assert.True(c.TryWritePrimitives(buffer, out count));
        Assert.Contains(buffer.Take(count), p => p.Color == new System.Numerics.Vector4(1, .75f, .15f, 1) && p.Geometry == new System.Numerics.Vector4(0, 9, .5f, 22));
    }
}
