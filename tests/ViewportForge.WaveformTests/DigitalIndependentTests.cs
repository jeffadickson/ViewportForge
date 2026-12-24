using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Waveforms;
using Xunit;
namespace ViewportForge.WaveformTests;
/// <summary>Independent numerical/domain cases added during simulated review.</summary>
public sealed class DigitalIndependentTests
{
    [Fact]
    public void SnapPreservesExactTransitionAtFullSignedRightEndpoint()
    {
        using var source=new DigitalEventSource([new(long.MinValue,default),new(long.MaxValue,new(1,0,0))],1,long.MaxValue);
        var controller=new DigitalWaveformController(new DigitalEnvelopeIndex(source));
        Assert.Equal(ViewportOutcome.Success,controller.Execute(new(ViewportAction.SnapCursor,new(1279,1))));
        Assert.NotNull(controller.InspectCursor());
        Assert.Equal(long.MaxValue,controller.InspectCursor()!.Value.Tick);
        Assert.Equal(1UL,controller.InspectCursor()!.Value.Value.Ones);
    }
    [Fact]
    public void SnapInspectionDoesNotRoundBackToPrecedingHeldState()
    {
        using var source=new DigitalEventSource([new(0,default),new(12345,new(1,0,0))],1,999999);
        var controller=new DigitalWaveformController(new DigitalEnvelopeIndex(source));
        Assert.Equal(ViewportOutcome.Success,controller.Execute(new(ViewportAction.SnapCursor,new(15,1))));
        Assert.Equal(12345,controller.InspectCursor()!.Value.Tick);
        Assert.Equal(1UL,controller.InspectCursor()!.Value.Value.Ones);
    }
    [Fact]
    public void ReverseMeasurementDeltaUsesSignedInt128AndSingleTickGeometryRemainsBounded()
    {
        using var source=new DigitalEventSource([new(long.MinValue,new(0,1,2))],2,long.MaxValue);
        var controller=new DigitalWaveformController(new DigitalEnvelopeIndex(source));
        controller.Execute(new(ViewportAction.Select,new(640,1)));controller.Execute(new(ViewportAction.ToggleSelect,new(0,1)));
        Assert.Equal(-((Int128)long.MaxValue+1),controller.MeasurementDelta);
        using var oneTickSource=new DigitalEventSource([new(long.MaxValue,new(0,1,2))],2,long.MaxValue);
        var single=new DigitalWaveformController(new DigitalEnvelopeIndex(oneTickSource));single.Execute(new(ViewportAction.Resize,new(8192,8192)));
        var geometry=new Primitive[32768];Assert.True(single.TryWritePrimitives(geometry,out int count));Assert.InRange(count,1,32768);Assert.All(geometry.Take(count),p=>Assert.True(p.IsValid));
    }
}
