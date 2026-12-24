using ViewportForge.Data;
using Xunit;
using CsCheck;
namespace ViewportForge.DataTests;
public class RobustnessTests
{
 [Fact] public void AllUnknownAndZeroVectorWidths()
 {
  foreach(int length in new[]{0,1,3,4,7,8,9,63,64,65,129}){
   var unknown=Enumerable.Repeat(double.NaN,length).ToArray();foreach(bool simd in new[]{false,true}){var b=AnalogReduction.Reduce(unknown,simd);Assert.Equal(length,b.UnknownCount);Assert.True(double.IsNaN(b.Minimum));Assert.True(double.IsNaN(b.Maximum));}
   var zeros=Enumerable.Repeat(-0d,length+1).ToArray();var z=AnalogReduction.Reduce(zeros);Assert.Equal(0,BitConverter.DoubleToInt64Bits(z.Minimum));Assert.Equal(0,BitConverter.DoubleToInt64Bits(z.Maximum));
   var infinite=new double[length+1];infinite[length]=double.NegativeInfinity;Assert.Throws<ArgumentException>(()=>AnalogReduction.Reduce(infinite));
  }
 }
 [Fact] public void RandomizedRangesAndPartitionsMatchScan()
 {
  Gen.Int[1,10000].Sample(seed=>{
   var rng=new Random(seed);int n=rng.Next(0,4000);var values=Enumerable.Range(0,n).Select(i=>i%11==0?double.NaN:(double)rng.Next(-100000,100000)).ToArray();using var source=new UniformAnalogSource(values);var index=new AnalogEnvelopeIndex(source,seed%2==0);var bins=new AnalogBucket[17];
   for(int trial=0;trial<20;trial++){
    int start=rng.Next(n+1),end=rng.Next(start,n+1);Check(values,start,end,index.Query(start,end));int count=index.WriteEnvelope(start,end,bins);Assert.Equal(Math.Min(17,end-start),count);
    for(int i=0;i<count;i++){long a=start+(long)((decimal)(end-start)*i/count);long b=start+(long)((decimal)(end-start)*(i+1)/count);Assert.Equal(a,bins[i].Start);Assert.Equal(b,bins[i].EndExclusive);Check(values,(int)a,(int)b,bins[i]);}
   }
  },seed:"5646120509002",iter:200,threads:1);
 }
 [Fact] public async Task MappedRetirementWaitsForReadersAndRejectsLateReads()
 {
  var path=Path.GetTempFileName();try{
   File.WriteAllBytes(path,Enumerable.Repeat(BitConverter.GetBytes(7d),10000).SelectMany(x=>x).ToArray());using var source=new MappedAnalogSource(path,10000);
   var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var reader=Task.Run(()=>{var copy=new double[10000];source.CopySamples(0,copy);ready.SetResult();for(int i=0;i<10000;i++){try{source.CopySamples(0,copy);Assert.All(copy,x=>Assert.Equal(7,x));}catch(ObjectDisposedException){return;}}});
   await ready.Task;source.Dispose();await reader;Assert.Throws<ObjectDisposedException>(()=>source.Read(0));source.Dispose();
  }finally{File.Delete(path);}
 }
 [Fact] public void EmptyMappingsAndBadFiles()
 {
  var path=Path.GetTempFileName();try{using(var empty=new MappedAnalogSource(path,0)){empty.CopySamples(0,[]);Assert.Equal(0,empty.LowerBound(1));Assert.Throws<ArgumentOutOfRangeException>(()=>empty.Read(0));}
   File.WriteAllBytes(path,BitConverter.GetBytes(double.PositiveInfinity));Assert.Throws<ArgumentException>(()=>new MappedAnalogSource(path,1));File.WriteAllBytes(path,[1,2,3]);Assert.Throws<ArgumentException>(()=>new MappedAnalogSource(path,0));
   Assert.Throws<ArgumentOutOfRangeException>(()=>new MappedAnalogSource(path,1_000_000_001));
  }finally{File.Delete(path);}
 }
 [Fact] public void CancelledConstructionAndSourceBounds()
 {
  using var source=new UniformAnalogSource([1]);using var cancel=new CancellationTokenSource();cancel.Cancel();Assert.Throws<OperationCanceledException>(()=>new AnalogEnvelopeIndex(source,cancellationToken:cancel.Token));Assert.Throws<ArgumentNullException>(()=>new AnalogEnvelopeIndex(null!));
  using var nonuniform=new NonuniformAnalogSource([0],[1]);Assert.Throws<ArgumentOutOfRangeException>(()=>nonuniform.Read(-1));Assert.Throws<ArgumentOutOfRangeException>(()=>nonuniform.GetTimeOffset(1));Assert.Throws<ArgumentOutOfRangeException>(()=>nonuniform.LowerBound(double.PositiveInfinity));nonuniform.Dispose();Assert.Throws<ObjectDisposedException>(()=>nonuniform.LowerBound(0));Assert.Throws<ObjectDisposedException>(()=>nonuniform.GetTimeOffset(0));Assert.Throws<ObjectDisposedException>(()=>nonuniform.CopySamples(0,new double[1]));
 }
 static void Check(double[] values,int start,int end,AnalogBucket actual){double min=double.NaN,max=double.NaN;long unknown=0;for(int i=start;i<end;i++){double v=values[i];if(double.IsNaN(v)){unknown++;continue;}if(double.IsNaN(min)||v<min)min=v;if(double.IsNaN(max)||v>max)max=v;}Assert.Equal(start,actual.Start);Assert.Equal(end,actual.EndExclusive);Assert.Equal(unknown,actual.UnknownCount);Assert.Equal(min,actual.Minimum);Assert.Equal(max,actual.Maximum);}
}
