using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Interaction;
using Xunit;

namespace ViewportForge.InteractionTests;

/// <summary>Independent hand-derived fixtures for public interaction and physical geometry contracts.</summary>
public sealed class GeometryOracleTests
{
    [Fact]
    public void DiscoveryPreservesStableCommandIdentifiersAndUsableDescriptions()
    {
        // Consumers persist these public identifiers; empty or duplicate entries break dispatch/discovery.
        var expected = new[] { "viewport.pan", "viewport.zoom", "viewport.select", "viewport.reset", "viewport.undo", "viewport.redo", "viewport.resize", "viewport.boxZoom", "viewport.boxSelect", "viewport.toggleSelect", "viewport.moveCursor", "viewport.snapCursor", "viewport.clearCursor" };
        var metadata = ViewportController.Commands.ToArray();
        Assert.Equal(expected, metadata.Select(m => m.Identifier));
        Assert.Equal(Enum.GetValues<ViewportAction>(), metadata.Select(m => m.Action));
        Assert.All(metadata, m => Assert.False(string.IsNullOrWhiteSpace(m.Description)));
    }

    [Fact]
    public void ZeroAreaShapesAreAcceptedButCannotBeHitOrProduceFill()
    {
        var controller = new ViewportController([new(0, 10, 10, 0, 20), new(1, 20, 20, 20, 0)], new(default, 1));
        Assert.Equal(-1, controller.HitTest(new(10, 15)));
        Assert.Equal(-1, controller.HitTest(new(25, 20)));
        Assert.Equal(-1, controller.SelectedId);
        Assert.DoesNotContain(Frame(controller), p => p.Parameters.X == 0);
        Assert.Throws<ArgumentException>(() => new ViewportController([new(0, 0, double.MaxValue, 1, double.MaxValue)], new(default, 1)));
        Assert.Throws<ArgumentException>(() => new ViewportController([new(0, 0, 0, 1, double.NegativeInfinity)], new(default, 1)));
        Assert.Throws<ArgumentException>(() => new ViewportController([new(0, 0, 0, double.NaN, 1)], new(default, 1)));
    }

    [Fact]
    public void IndependentDimensionChangesIncrementRevisionOnceAndZeroEitherDimensionEmptiesFrame()
    {
        var controller = new ViewportController([], new(default, 1));
        Assert.Equal(ViewportOutcome.Success, controller.Execute(new(ViewportAction.Resize, new(8192, 720))));
        Assert.Equal(8192, controller.Width); Assert.Equal(720, controller.Height); Assert.Equal(1UL, controller.Revision);
        Assert.Equal(ViewportOutcome.Success, controller.Execute(new(ViewportAction.Resize, new(8192, 8192))));
        Assert.Equal(8192, controller.Height); Assert.Equal(2UL, controller.Revision);
        controller.Execute(new(ViewportAction.Resize, new(8192, 8192)));
        Assert.Equal(2UL, controller.Revision);
        controller.Execute(new(ViewportAction.Resize, new(0, 8192)));
        Assert.Empty(Frame(controller)); Assert.Equal(3UL, controller.Revision);
        controller.Execute(new(ViewportAction.Resize, new(8192, 0)));
        Assert.Empty(Frame(controller)); Assert.Equal(4UL, controller.Revision);
    }

    [Fact]
    public void ResizeAndHistoryRejectOverflowingVisibleBoundsWithoutConsumingHistory()
    {
        var controller = new ViewportController([], new(default, 1e-305));
        Assert.Equal(ViewportOutcome.InvalidInput, controller.Execute(new(ViewportAction.Resize, new(8192, 8192))));
        Assert.Equal(0UL, controller.Revision); Assert.Equal(1280, controller.Width);
        controller.Execute(new(ViewportAction.Zoom, default, 10));
        Assert.Equal(ViewportOutcome.Success, controller.Execute(new(ViewportAction.Resize, new(8192, 8192))));
        var camera = controller.Camera; var revision = controller.Revision;
        Assert.Equal(ViewportOutcome.InvalidInput, controller.Execute(new(ViewportAction.Undo, default)));
        Assert.Equal(camera, controller.Camera); Assert.Equal(revision, controller.Revision);
        controller.Execute(new(ViewportAction.Resize, new(1280, 720)));
        Assert.Equal(ViewportOutcome.Success, controller.Execute(new(ViewportAction.Undo, default)));
        Assert.Equal(1e-305, controller.Camera.Scale);
        // The same validity rule applies when restoring the forward history direction.
        controller.Execute(new(ViewportAction.Redo, default));
        controller.Execute(new(ViewportAction.Zoom, default, .1));
        controller.Execute(new(ViewportAction.Undo, default));
        controller.Execute(new(ViewportAction.Resize, new(8192, 8192)));
        camera = controller.Camera; revision = controller.Revision;
        Assert.Equal(ViewportOutcome.InvalidInput, controller.Execute(new(ViewportAction.Redo, default)));
        Assert.Equal(camera, controller.Camera); Assert.Equal(revision, controller.Revision);
    }

    [Theory]
    [InlineData(2, 5, -5, 90, 190, 10, 110)]
    [InlineData(4, 5, -5, 60, 140, 20, 100)]
    [InlineData(.5, 10, -10, 95, 195, 5, 105)]
    public void NiceGridSpacingAndOriginPhaseMatchIndependentPhysicalFixtures(double scale, double originX, double originY,
        float firstX, float secondX, float firstY, float secondY)
    {
        // At scales 2, 4 and .5 the near-64-pixel nice world spacings are 50, 20 and 200.
        // These fixtures independently exercise both remainder signs and physical scaling.
        var controller = new ViewportController([], new(new(originX, originY), scale));
        controller.Execute(new(ViewportAction.Resize, new(200, 120)));
        var grid = Frame(controller).Where(p => p.Color == new Vector4(.13f, .16f, .2f, 1)).ToArray();
        var clip = new Vector4(0, 0, 200, 120); var color = new Vector4(.13f, .16f, .2f, 1);
        Primitive[] expected = [Primitive.Line(firstX, 0, firstX, 120, 1, color, clip), Primitive.Line(secondX, 0, secondX, 120, 1, color, clip),
            Primitive.Line(0, firstY, 200, firstY, 1, color, clip), Primitive.Line(0, secondY, 200, secondY, 1, color, clip)];
        Assert.Equal(expected, grid);
    }

    [Fact]
    public void AxisAndGridGeometryHaveAnalyticPositionsWidthsClipsAndPaintOrder()
    {
        var controller = new ViewportController([], new(new(-10, -20), 2));
        controller.Execute(new(ViewportAction.Resize, new(200, 120)));
        var clip = new Vector4(0, 0, 200, 120); var grid = new Vector4(.13f, .16f, .2f, 1);
        Primitive[] expected = [Primitive.Line(20, 0, 20, 120, 1, grid, clip), Primitive.Line(120, 0, 120, 120, 1, grid, clip),
            Primitive.Line(0, 40, 200, 40, 1, grid, clip),
            Primitive.Line(20, 0, 20, 120, 2, new(.45f, .25f, .25f, 1), clip),
            Primitive.Line(0, 40, 200, 40, 2, new(.25f, .45f, .25f, 1), clip)];
        Assert.Equal(expected, Frame(controller));
    }

    [Fact]
    public void LargeWorldFillAndOriginalSelectionEdgesMatchAnalyticClippedGeometry()
    {
        const double origin = 1e12;
        var controller = new ViewportController([new(1, origin - 5, origin + 10, 20, 50), new(2, origin + 45, origin + 35, 20, 10),
            new(3, origin + 5, origin - 20, 5, 5)], new(new(origin, origin), 2));
        controller.Execute(new(ViewportAction.Resize, new(100, 80)));
        controller.Execute(new(ViewportAction.Select, new(10, 30)));
        var clip = new Vector4(0, 0, 100, 80); var grid = new Vector4(.13f, .16f, .2f, 1);
        var fill = new Vector4(.2f, .55f, .8f, 1); var gold = new Vector4(1, .75f, .15f, 1);
        Primitive[] expected = [Primitive.Line(0, 0, 0, 80, 1, grid, clip), Primitive.Line(0, 0, 100, 0, 1, grid, clip),
            Primitive.Rectangle(0, 20, 30, 60, fill, clip), Primitive.Rectangle(90, 70, 10, 10, fill, clip),
            Primitive.Rectangle(0, 19, 31, 2, gold, clip), Primitive.Rectangle(29, 19, 2, 61, gold, clip)];
        Assert.Equal(expected, Frame(controller));
        Assert.Equal(-1, controller.HitTest(new(10, 19.999)));
        Assert.Equal(-1, controller.HitTest(new(30, 30)));
        Assert.Equal(2, controller.HitTest(new(99, 79)));
    }

    [Fact]
    public void SelectionStrokeOutsideMaximumPhysicalCoordinateRetainsItsVisibleInnerBand()
    {
        var controller = new ViewportController([new(0, 0, 10, 8192.5, 20)], new(default, 1));
        controller.Execute(new(ViewportAction.Resize, new(8192, 100)));
        controller.Execute(new(ViewportAction.Select, new(5, 20)));
        var primitives = Frame(controller); var gold = new Vector4(1, .75f, .15f, 1);
        Assert.Contains(Primitive.Rectangle(8191.5f, 9, .5f, 22, gold, new(0, 0, 8192, 100)), primitives);
        Assert.All(primitives, p => Assert.True(p.IsValid));
    }

    private static Primitive[] Frame(ViewportController controller)
    {
        var buffer = new Primitive[8192];
        Assert.True(controller.TryWritePrimitives(buffer, out var count));
        return buffer[..count];
    }
}
