using Xunit;
using CsCheck;
using TextPerformanceProbe;
namespace ViewportForge.TextPerformanceTests;
public class Contracts
{
 private static object? escape;
 [Fact] public void FullMatrixMatchesQualificationContract()
 {
  Assert.Equal(new Case[]{new(1280,720,16,256),new(1280,720,16,4096),new(3840,2160,16,256),new(3840,2160,16,4096),new(3840,2160,32,256),new(3840,2160,32,4096),new(7680,4320,32,4096)},Workload.Cases(false));
  foreach(var size in new[]{16,32})
  {
   var labels=Workload.Labels(new(3840,2160,size,4096),0);
   Assert.Equal(8,labels[0].Y);Assert.All(labels,label=>Assert.Equal(8,label.X));
   for(int i=1;i<labels.Length;i++)Assert.Equal(size+4,labels[i].Y-labels[i-1].Y);
  }
 }
 [Fact] public void MissingOutputValueAndFlagValueAreRejected()
 {
  Assert.Throws<ArgumentException>(()=>Options.Parse(["--output"]));
  Assert.Throws<ArgumentException>(()=>Options.Parse(["--output","--quick"]));
  Assert.Throws<ArgumentException>(()=>Options.Parse(["--quick","--output"]));
 }
 [Fact] public void PercentilesRejectOneInvalidMemberAmongValidMembers()
 {
  Assert.Throws<ArgumentException>(()=>Metrics.Percentile([1,double.PositiveInfinity,3],.5));
  Assert.Throws<ArgumentException>(()=>Metrics.Percentile([1,double.NaN,3],.5));
  Assert.Throws<ArgumentException>(()=>Metrics.Percentile([1,-1,3],.5));
 }
 [Fact] public void PixelContractValidatesCompleteRgbaAndToleranceBoundaries()
 {
  Assert.Throws<ArgumentException>(()=>Metrics.Compare([0,0,0],[0,0,0],2));
  Assert.Throws<ArgumentException>(()=>Metrics.Compare(new byte[4],new byte[8],2));
  Assert.Throws<ArgumentException>(()=>Metrics.Compare([],[],256));
  Assert.Equal(new Difference(0,0,-1),Metrics.Compare([],[],0));
  Assert.Equal(new Difference(255,0,-1),Metrics.Compare([0,0,0,0],[255,255,255,255],255));
  Assert.Equal(new Difference(2,1,0),Metrics.Compare([0,0,0,0],[1,2,0,0],0));
  Assert.Equal(new Difference(1,1,3),Metrics.Compare([0,0,0,0],[0,0,0,1],0));
 }
 [Fact] public void DifferentPixelArraysMatchIndependentOracle()=>Gen.Int[1,10000].Sample(seed:"564612072102",iter:500,threads:1,assert:seed=>
 {
  var random=new Random(seed);var a=new byte[4*random.Next(1,65)];var b=new byte[a.Length];random.NextBytes(a);random.NextBytes(b);int tolerance=random.Next(256);
  var deltas=a.Zip(b,(x,y)=>Math.Abs((int)x-y)).ToArray();
  int expectedMaximum=deltas.Max();int expectedMismatch=deltas.Chunk(4).Count(pixel=>pixel.Any(delta=>delta>tolerance));
  int expectedFirst=Array.FindIndex(deltas,delta=>delta>tolerance);
  Assert.Equal(new Difference(expectedMaximum,expectedMismatch,expectedFirst),Metrics.Compare(a,b,tolerance));
 });
 [Fact] public void AllocationBoundaryHasPositiveControl(){Action empty=()=>{};empty();Metrics.Allocated(empty);Assert.Equal(0,Metrics.Allocated(empty));Action allocate=()=>escape=new byte[1024];allocate();Assert.True(Metrics.Allocated(allocate)>=1024);Assert.Equal("1280x720-16px-256",new Case(1280,720,16,256).Id);}
 [Fact] public void PercentileUsesNearestRank(){Assert.Equal(95,Metrics.Percentile(Enumerable.Range(1,100).Select(x=>(double)x).ToArray(),.95));Assert.Equal(1,Metrics.Percentile([1],1));}
 [Fact] public void RejectMalformed(){foreach(var args in new string[][]{[],["--quick"],["--output","missing"],["--unknown"],["--output",Path.GetTempPath(),"--quick","--quick"],["--output",Path.GetTempPath(),"--preview","--preview"],["--output",Path.GetTempPath(),"--output",Path.GetTempPath()]})Assert.Throws<ArgumentException>(()=>Options.Parse(args));}
 [Fact] public void AcceptOptions(){var o=Options.Parse(["--output",Path.GetTempPath(),"--quick","--preview"]);Assert.True(o.Quick);Assert.True(o.Preview);Assert.Equal(Path.GetFullPath(Path.GetTempPath()),o.Output);}
 [Fact] public void WorkloadBounds(){Assert.Single(Workload.Cases(true));foreach(var c in Workload.Cases(false)){Assert.Equal(c.Placements,Workload.Labels(c,0).Sum(x=>x.Text!.Length));Assert.InRange(Workload.Labels(c,31).Length,1,32);Assert.NotEqual(Workload.Labels(c,0)[0].Text,Workload.Labels(c,31)[0].Text);}}
 [Fact] public void RejectInvalidMath(){foreach(var x in new[]{double.NaN,double.PositiveInfinity,-1d,0,1.1})Assert.Throws<ArgumentException>(()=>Metrics.Percentile([1],x));Assert.Throws<ArgumentException>(()=>Metrics.Percentile([],1));Assert.Throws<ArgumentException>(()=>Metrics.Percentile([-1],1));Assert.Throws<ArgumentException>(()=>Metrics.Percentile([double.NaN],1));Assert.Throws<ArgumentException>(()=>Metrics.Compare([1],[],2));Assert.Throws<ArgumentException>(()=>Metrics.Compare([],[],-1));Assert.Throws<ArgumentOutOfRangeException>(()=>Workload.Labels(new(1,1,15,256),0));Assert.Throws<ArgumentOutOfRangeException>(()=>Workload.Labels(new(1,1,16,257),0));Assert.Throws<ArgumentOutOfRangeException>(()=>Workload.Labels(new(1,1,16,256),32));}
 [Fact] public void PixelTolerance(){var a=new byte[8];var b=new byte[8];b[0]=2;Assert.Equal(0,Metrics.Compare(a,b,2).MismatchedPixels);b[4]=3;var d=Metrics.Compare(a,b,2);Assert.Equal(1,d.MismatchedPixels);Assert.Equal(3,d.MaximumError);Assert.Equal(4,d.FirstByte);}
 [Fact] public void RandomizedPercentileAndPixels()=>Gen.Int[1,10000].Sample(seed:"564612072101",iter:500,threads:1,assert:seed=>{var r=new Random(seed);int n=r.Next(1,200);double[] values=Enumerable.Range(0,n).Select(_=>(double)r.Next(10000)).ToArray();double p=r.Next(1,101)/100d;var sorted=values.Order().ToArray();int rank=Math.Max(1,(int)Math.Ceiling(p*n));Assert.Equal(sorted[rank-1],Metrics.Percentile(values,p));var a=new byte[64];r.NextBytes(a);Assert.Equal(new Difference(0,0,-1),Metrics.Compare(a,(byte[])a.Clone(),2));});
}


