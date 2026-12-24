using CsCheck;
using System.Runtime.CompilerServices;
using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;
public sealed class DigitalPropertyTests
{
    // A dropped interior event or wrong leaf boundary changes this independent tick-by-tick union.
    [Fact]
    public void HierarchyMatchesIndependentHeldTickOracle()
    {
        Gen.Int[1,10000].Sample(seed:"5646120601001",iter:120,threads:1,assert: seed=>{
            var random=new Random(seed);var raw=new DigitalEvent[513];
            for(int i=0;i<raw.Length;i++){ulong one=0,x=0,z=0;for(int bit=0;bit<8;bit++){switch(random.Next(4)){case 1:one|=1UL<<bit;break;case 2:x|=1UL<<bit;break;case 3:z|=1UL<<bit;break;}}raw[i]=new(i*2,new(one,x,z));}
            using var source=new DigitalEventSource(raw,8,1100);var index=new DigitalEnvelopeIndex(source);
            for(int k=0;k<30;k++){int start=random.Next(1101),end=random.Next(start,1102);var actual=index.Query(start,end);if(start==end){Assert.False(actual.HasValue);continue;}
                ulong zero=0,one=0,x=0,z=0;for(int tick=start;tick<end;tick++){var v=raw[Math.Min(tick/2,512)].Value;zero|=255&~(v.Ones|v.Unknown|v.HighImpedance);one|=v.Ones;x|=v.Unknown;z|=v.HighImpedance;}
                Assert.True(actual.HasValue);Assert.Equal(raw[Math.Min(start/2,512)].Value,actual.FirstValue);Assert.Equal(zero,actual.SeenZero);Assert.Equal(one,actual.SeenOne);Assert.Equal(x,actual.SeenUnknown);Assert.Equal(z,actual.SeenHighImpedance);
                long changes=0;for(long i=1;i<source.Count;i++){long tick=source.GetEvent(i).Tick;if(tick>start&&tick<end)changes++;}Assert.Equal(changes,actual.TransitionCount);
            }
        });
    }
    [Fact]
    public void MasksFormattingAndMalformedInputsAreExplicit()
    {
        Assert.True(new DigitalValue(1UL<<63,0,0).IsValid(64));Assert.False(new DigitalValue(1UL<<63,0,0).IsValid(63));
        Assert.False(new DigitalValue(1,1,0).IsValid(1));Assert.False(default(DigitalValue).IsValid(0));Assert.False(default(DigitalValue).IsValid(65));
        Span<char> text=stackalloc char[4];Assert.True(new DigitalValue(8,4,2).TryFormatBinary(4,text,out int count));Assert.Equal(4,count);Assert.Equal("1XZ0",text.ToString());
        Assert.False(default(DigitalValue).TryFormatBinary(4,text[..3],out count));Assert.Equal(0,count);
        Assert.Throws<ArgumentException>(()=>new DigitalValue(1,1,0).TryFormatBinary(1,new char[1],out _));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new DigitalEventSource([],1,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new DigitalEventSource([new(0,default)],65,0));
        Assert.Throws<ArgumentException>(()=>new DigitalEventSource([new(1,default),new(0,default)],1,2));
        Assert.Throws<ArgumentException>(()=>new DigitalEventSource([new(0,new(0,1,1))],1,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new DigitalEventSource([new(1,default)],1,0));
    }
    [Fact]
    public void CopiedOwnershipRangesDisposalAndQueryBounds()
    {
        DigitalEvent[] input=[new(-5,default),new(0,new(1,0,0))];using var source=new DigitalEventSource(input,1,5);input[0]=new(4,new(1,0,0));Assert.Equal(-5,source.FirstTick);Assert.Equal(64,source.StorageBytes);
        var copied=new DigitalEvent[2];source.CopyEvents(0,copied);Assert.Equal(-5,copied[0].Tick);source.CopyEvents(2,[]);
        Assert.Throws<ArgumentOutOfRangeException>(()=>source.GetEvent(-1));Assert.Throws<ArgumentOutOfRangeException>(()=>source.CopyEvents(long.MaxValue,copied));Assert.Throws<ArgumentOutOfRangeException>(()=>source.CopyEvents(1,copied));
        Assert.False(source.TryGetValue(6,out _));var index=new DigitalEnvelopeIndex(source);Assert.Same(source,index.Source);Assert.True(index.StorageBytes>0);
        Assert.Throws<ArgumentOutOfRangeException>(()=>index.Query(-6,0));Assert.Throws<ArgumentOutOfRangeException>(()=>index.Query(1,0));Assert.Throws<ArgumentOutOfRangeException>(()=>index.Query(0,7));Assert.False(index.Query(6,6).HasValue);
        source.Dispose();source.Dispose();Assert.Throws<ObjectDisposedException>(()=>source.GetEvent(0));Assert.Throws<ObjectDisposedException>(()=>source.CopyEvents(0,copied));Assert.Throws<ObjectDisposedException>(()=>source.UpperBound(0));Assert.Throws<ObjectDisposedException>(()=>source.TryGetValue(0,out _));Assert.Throws<ObjectDisposedException>(()=>index.Query(0,0));
    }
    [Fact]
    public void WarmHierarchyQueryAllocatesZeroWithEscapingAllocationControl()
    {
        using var source=new DigitalEventSource(Enumerable.Range(0,1000).Select(i=>new DigitalEvent(i,new((ulong)(i%2),0,0))).ToArray(),1,1000);var index=new DigitalEnvelopeIndex(source);
        Measure(index);Assert.Equal(0,Measure(index));long before=GC.GetAllocatedBytesForCurrentThread();object control=new byte[1024];Assert.True(GC.GetAllocatedBytesForCurrentThread()>before);GC.KeepAlive(control);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long Measure(DigitalEnvelopeIndex index){long before=GC.GetAllocatedBytesForCurrentThread();ulong sum=0;for(int i=0;i<1000;i++)sum|=index.Query(i%100,900).SeenOne;long bytes=GC.GetAllocatedBytesForCurrentThread()-before;GC.KeepAlive(sum);return bytes;}
}
