using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;
public sealed class DigitalTests
{
    [Fact]
    public void CoalescesDuplicateChainBeforeCompressingHeldValue()
    {
        using var source = new DigitalEventSource([new(0, default), new(5, new(1,0,0)), new(5, default), new(10,new(0,1,0))], 1, 20);
        Assert.Equal(2, source.Count);
        Assert.Equal(new DigitalEvent(10,new(0,1,0)), source.GetEvent(1));
        Assert.False(source.TryGetValue(-1, out _));
        Assert.True(source.TryGetValue(20, out var v)); Assert.Equal(new DigitalValue(0,1,0),v);
    }
    [Fact]
    public void EnvelopePreservesPulseAndExactFullDomain()
    {
        using var source = new DigitalEventSource([new(long.MinValue,default),new(0,new(1,0,0)),new(1,default)],1,long.MaxValue);
        var index = new DigitalEnvelopeIndex(source);
        var e=index.Query(long.MinValue,(Int128)long.MaxValue+1);
        Assert.Equal(2,e.TransitionCount); Assert.Equal(1UL,e.SeenZero); Assert.Equal(1UL,e.SeenOne);
        Assert.False(index.Query(0,0).HasValue);
        Assert.Equal(0,index.Query(0,1).TransitionCount);
    }
}
