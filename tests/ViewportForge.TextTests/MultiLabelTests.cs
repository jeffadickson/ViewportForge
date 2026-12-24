using System.Numerics;
using ViewportForge.Avalonia;
using ViewportForge.Text;
using Xunit;
namespace ViewportForge.Tests;
/// <summary>Shares the process's single native dispatcher with the existing shaping proof.</summary>
public static class MultiLabelTests
{
    /// <summary>Checks bounded label preparation, independent placement and atomic glyph export.</summary>
    public static void RunNativeAssertions()
    {
        RejectedViewportResizePreservesDimensionsAndRecovers();
        RenderedRevisionDoesNotFollowUndrawnControllerPreparation();
        using var cache=new AvaloniaGlyphCache();
        var batch = Enumerable.Repeat(new TextLabel("AAAA", 1, 1), 1024).ToArray();
        Assert.Equal(TextStatus.Success, cache.TryPrepareLabelBatch(batch, 24, out var many));
        using (many) Assert.Equal(4096, many!.GlyphCount);
        Assert.Equal(TextStatus.InvalidInput, cache.TryPrepareLabelBatch([..batch, new("",0,0)], 24, out _));
        batch[0] = new("AAAAA",0,0);
        Assert.Equal(TextStatus.InvalidInput, cache.TryPrepareLabelBatch(batch, 24, out _));
        Assert.Equal(TextStatus.Success,cache.TryPrepareLabels([new("A",0,0),new("A",100,40)],24,out var pair));
        using(pair)
        {
            GlyphQuad[] quads=new GlyphQuad[16];Assert.True(pair!.TryWriteGlyphs(quads,Vector4.One,new(0,0,300,100),0,0,out int n));Assert.Equal(2,n);
            Assert.Equal(100,quads[1].Geometry.X-quads[0].Geometry.X);Assert.Equal(40,quads[1].Geometry.Y-quads[0].Geometry.Y);
            var sentinel=GlyphQuad.Create(pair.AtlasSnapshot.GetEntry(0),9,9,Vector4.One,new(0,0,10,10));Array.Fill(quads,sentinel);
            Assert.False(pair.TryWriteGlyphs(quads.AsSpan(0,1),Vector4.One,new(0,0,300,100),0,0,out _));Assert.All(quads,q=>Assert.Equal(sentinel.Geometry,q.Geometry));
        }
        int before=cache.Count;
        foreach(var labels in new[]{new TextLabel[33],new[]{new TextLabel("B",0,0),new TextLabel("\ud800",0,0)},new[]{new TextLabel("B",float.NaN,0)},new[]{new TextLabel("B",8193,0)},new[]{new TextLabel(new string('A',1025),0,0)},Enumerable.Repeat(new TextLabel(new string('A',1024),0,0),5).ToArray()})
        {Assert.Equal(TextStatus.InvalidInput,cache.TryPrepareLabels(labels,24,out var rejected));Assert.Null(rejected);Assert.Equal(before,cache.Count);}
        Assert.Equal(TextStatus.Success,cache.TryPrepareLabels(Enumerable.Repeat(new TextLabel("",-8192,8192),32).ToArray(),24,out var maximumLabels));maximumLabels!.Dispose();
        Assert.Equal(TextStatus.Success,cache.TryPrepareLabels(Enumerable.Repeat(new TextLabel(new string('A',1024),0,0),4).ToArray(),24,out var maximumText));
        using(maximumText)Assert.Equal(4096,maximumText!.GlyphCount);
        Assert.Equal(TextStatus.Success,cache.TryPrepareLabels([new(" A",8192,0),new("A",0,0)],24,out var edge));
        using(edge)
        {
            var quads=new GlyphQuad[8];Assert.True(edge!.TryWriteGlyphs(quads,Vector4.One,new(0,0,100,100),0,0,out int n));Assert.Equal(1,n);
        }
        Assert.Equal(TextStatus.Success,cache.TryPrepareLabels([],24,out var empty));
        using(empty)
        {
            Assert.False(empty!.TryWriteGlyphs([],new(float.NaN),new(0,0,100,100),0,0,out _));
            Assert.False(empty.TryWriteGlyphs([],Vector4.One,new(0,0,-1,100),0,0,out _));
            Assert.False(empty.TryWriteGlyphs([],Vector4.One,new(0,0,100,100),.5f,0,out _));
            Assert.True(empty.TryWriteGlyphs([],Vector4.One,new(0,0,100,100),0,0,out int n));Assert.Equal(0,n);
        }
    }
    private static void RejectedViewportResizePreservesDimensionsAndRecovers()
    {
        var controller=new ViewportForge.Interaction.ViewportController([],new(default,1e-305));
        using var viewport=new EngineeringViewport(controller);
        viewport.Measure(new global::Avalonia.Size(8192,8192));viewport.Arrange(new global::Avalonia.Rect(0,0,8192,8192));
        var rejected=new global::Avalonia.Media.DrawingGroup();using(var context=rejected.Open())viewport.Render(context);
        Assert.Equal(ViewportForge.Interaction.ViewportOutcome.InvalidInput,viewport.LastResizeOutcome);
        Assert.Equal(0,viewport.PreparedFrames);Assert.Equal(1280,controller.Width);Assert.Equal(720,controller.Height);
        viewport.Measure(new global::Avalonia.Size(1280,720));viewport.Arrange(new global::Avalonia.Rect(0,0,1280,720));
        // DrawingGroup rejects custom operations; a real raster drawing context exercises successful recovery.
        using var recovered=new global::Avalonia.Media.Imaging.RenderTargetBitmap(new(1280,720),new(96,96));using(var context=recovered.CreateDrawingContext())viewport.Render(context);
        Assert.Equal(ViewportForge.Interaction.ViewportOutcome.Success,viewport.LastResizeOutcome);
        Assert.Equal(1,viewport.PreparedFrames);Assert.Equal(1280,controller.Width);Assert.Equal(720,controller.Height);
    }
    private static void RenderedRevisionDoesNotFollowUndrawnControllerPreparation()
    {
        var controller=new ViewportForge.Interaction.ViewportController([],new(default,1));
        using var viewport=new EngineeringViewport(controller);
        viewport.Measure(new global::Avalonia.Size(100,100));viewport.Arrange(new global::Avalonia.Rect(0,0,100,100));
        Assert.Null(viewport.RenderedRevision);
        using var target=new global::Avalonia.Media.Imaging.RenderTargetBitmap(new(100,100),new(96,96));
        using(var drawing=target.CreateDrawingContext())viewport.Render(drawing);
        ulong drawn=controller.Revision;Assert.Equal(drawn,viewport.RenderedRevision);
        controller.Execute(new(ViewportForge.Interaction.ViewportAction.Pan,new(1,0)));
        var geometry=new ViewportForge.Core.Primitive[32768];Assert.True(controller.TryWritePrimitives(geometry,out _));
        Assert.NotEqual(drawn,controller.Revision);Assert.Equal(drawn,viewport.RenderedRevision);
        using(var drawing=target.CreateDrawingContext())viewport.Render(drawing);
        Assert.Equal(controller.Revision,viewport.RenderedRevision);
    }
}
