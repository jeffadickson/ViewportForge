using System.Runtime.InteropServices;
using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;
/// <summary>Boundary and sparse-presence regressions prompted by mutation survivors.</summary>
public sealed class DigitalMutationTests
{
 [Fact] public void InclusiveSingleTickExtentAndFirstHeldValueAreRepresented()
 {
  using var source=new DigitalEventSource([new(7,new(1,0,0))],1,7);Assert.True(source.TryGetValue(7,out var v));Assert.Equal(1UL,v.Ones);
  string path=Path.GetTempFileName();try{DigitalEvent[] records=[new(-1,new(1,0,0)),new(5,default)];File.WriteAllBytes(path,MemoryMarshal.AsBytes(records.AsSpan()).ToArray());using var mapped=new MappedDigitalSource(path,2,1,5);Assert.True(mapped.TryGetValue(-1,out v));Assert.Equal(1UL,v.Ones);var copy=new DigitalEvent[1];mapped.CopyEvents(1,copy);Assert.Equal(records[1],copy[0]);}finally{File.Delete(path);}
 }
 [Fact] public void AlignedHierarchyUsesEveryDistinctSparseLeaf()
 {
  DigitalEvent[] events=Enumerable.Range(0,1024).Select(i=>new DigitalEvent(i,new(i%2==0?1UL<<(i/64):0,0,0))).ToArray();using var source=new DigitalEventSource(events,64,1023);var index=new DigitalEnvelopeIndex(source);
  for(int start=0;start<15;start++)for(int end=start+1;end<=16;end++){var e=index.Query(start*64,end*64);ulong expected=0;for(int leaf=start;leaf<end;leaf++)expected|=1UL<<leaf;Assert.Equal(expected,e.SeenOne);Assert.Equal(ulong.MaxValue,e.SeenZero);Assert.Equal((end-start)*64-1,e.TransitionCount);}
 }
}
