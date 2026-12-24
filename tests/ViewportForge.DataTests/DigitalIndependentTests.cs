using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;
/// <summary>Independent event-interval oracle at both signed extremes, across complete and partial hierarchy leaves.</summary>
public sealed class DigitalIndependentTests
{
 [Theory]
 [InlineData(long.MinValue)]
 [InlineData(long.MaxValue-1024)]
 public void ExtremeHierarchyMatchesDirectEventIntervals(long origin)
 {
  var events=new DigitalEvent[257];
  for(int i=0;i<events.Length;i++){ulong bit=1UL<<(i%64);events[i]=new(origin+i*3,new(i%4==1?bit:0,i%4==2?bit:0,i%4==3?bit:0));}
  using var source=new DigitalEventSource(events,64,origin+1024);var index=new DigitalEnvelopeIndex(source);
  foreach(int a in new[]{0,1,2,63,64,65,190,191,192,193,380,381,382,383,384,385,767,768,769,1023,1024})
  foreach(int b in new[]{0,1,2,63,64,65,190,191,192,193,380,381,382,383,384,385,767,768,769,1023,1024,1025})
  {
   if(b<a)continue;long start=origin+a;Int128 end=(Int128)origin+b;var actual=index.Query(start,end);
   if(a==b){Assert.False(actual.HasValue);continue;}
   // Intersect each held event interval directly, without a search or hierarchy model.
   ulong zeros=0,ones=0,x=0,z=0;long changes=0;DigitalValue? first=null;
   for(int i=0;i<events.Length;i++){
    Int128 left=events[i].Tick,right=i+1<events.Length?events[i+1].Tick:(Int128)source.LastTick+1;
    if(left>start&&left<end)changes++;
    if(left>=end||right<=start)continue;
    var v=events[i].Value;first??=v;zeros|=~(v.Ones|v.Unknown|v.HighImpedance);ones|=v.Ones;x|=v.Unknown;z|=v.HighImpedance;
   }
   Assert.True(actual.HasValue);Assert.Equal(first!.Value,actual.FirstValue);Assert.Equal(changes,actual.TransitionCount);Assert.Equal(zeros,actual.SeenZero);Assert.Equal(ones,actual.SeenOne);Assert.Equal(x,actual.SeenUnknown);Assert.Equal(z,actual.SeenHighImpedance);
  }
 }
}
