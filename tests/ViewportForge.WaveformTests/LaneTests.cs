using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Waveforms;
using Xunit;
namespace ViewportForge.WaveformTests;

public sealed class LaneTests
{
    [Fact]
    public void BorrowedGeometryPreservesCameraAndInvalidatesScratch()
    {
        using var a=new DigitalEventSource([new(0,new(0,0,0))],1,999);
        using var b=new DigitalEventSource(Enumerable.Range(0,1000).Select(i=>new DigitalEvent(i,new((ulong)i%2,0,0))).ToArray(),1,999);
        using var c=new DigitalEventSource([new(1,new(0,0,0))],1,999);
        var camera=new DigitalWaveformController(new DigitalEnvelopeIndex(a));
        var before=new Primitive[64];
        var after=new Primitive[64];
        Assert.True(camera.TryWritePrimitives(before,out var count));
        Assert.True(camera.TryWriteLane(new(b),after,out int n));
        Assert.InRange(n,2,64);
        Assert.False(camera.TryWriteLane(new(c),after,out _));
        Assert.Same(a,camera.Source);
        Assert.True(camera.TryWritePrimitives(after,out var restored));
        Assert.Equal(count,restored);
        Assert.Equal(before[..count],after[..count]);
    }

    [Fact]
    public void ExactSessionRestoreAndHistory()
    {
        using var data=new DigitalEventSource([new(long.MinValue,new(0,0,0))],1,long.MaxValue);
        var camera=new DigitalWaveformController(new DigitalEnvelopeIndex(data));
        var fitted=camera.Window;
        TimingWindow target=new(long.MaxValue,1,0,-1);
        Assert.Equal(ViewportOutcome.Success,camera.SetWindow(target));
        Assert.Equal(ViewportOutcome.InvalidInput,camera.SetWindow(new(1,Int128.MaxValue)));
        Assert.Equal(target,camera.Window);
        Assert.Equal(ViewportOutcome.Success,camera.Execute(new(ViewportAction.Undo,default)));
        Assert.Equal(fitted,camera.Window);
    }
}
