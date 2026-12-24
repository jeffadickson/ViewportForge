using ViewportForge.Data;
using Xunit;
using System.Runtime.CompilerServices;
using CsCheck;
namespace ViewportForge.DataTests;
public class SourceTests
{
 [Fact] public void UniformCopiesAndLowerBounds()
 {
  double[] values=[1,double.NaN,3]; using var source=new UniformAnalogSource(values,.5,1e15); values[0]=99;
  Assert.Equal(1,source.Read(0)); Assert.Equal(1e15,source.TimeOrigin); Assert.Equal(1,source.GetTimeOffset(2));
  Assert.Equal(2,source.LowerBound(.6)); Assert.Equal(0,source.LowerBound(-1)); Assert.Equal(3,source.LowerBound(2));
  double[] copy=new double[2]; source.CopySamples(1,copy); Assert.True(double.IsNaN(copy[0])); Assert.Equal(3,copy[1]);
  Assert.Throws<ArgumentOutOfRangeException>(()=>source.Read(3)); Assert.Throws<ArgumentOutOfRangeException>(()=>source.CopySamples(-1,copy));
  source.Dispose(); Assert.Throws<ObjectDisposedException>(()=>source.Read(0));
 }
 [Fact] public void NonuniformDuplicatesPreserveOrder()
 {
  using var source=new NonuniformAnalogSource([-.5,0,0,2],[10,20,30,40],1e15);
  Assert.Equal(1,source.LowerBound(0)); Assert.Equal(3,source.LowerBound(.001)); Assert.Equal(4,source.LowerBound(3));
  Assert.Equal(30,source.Read(2)); Assert.Equal(0,source.GetTimeOffset(2));
  Assert.Throws<ArgumentException>(()=>new NonuniformAnalogSource([1,0],[1,2]));
  Assert.Throws<ArgumentException>(()=>new NonuniformAnalogSource([double.NaN],[1]));
  Assert.Throws<ArgumentException>(()=>new NonuniformAnalogSource([0],[double.PositiveInfinity]));
  Assert.Throws<ArgumentException>(()=>new NonuniformAnalogSource([0,1],[1]));
 }
 [Fact] public void InvalidUniformAndEmpty()
 {
  Assert.Throws<ArgumentOutOfRangeException>(()=>new UniformAnalogSource([1],0));
  Assert.Throws<ArgumentOutOfRangeException>(()=>new UniformAnalogSource([1,2,3],double.MaxValue));
  Assert.Throws<ArgumentOutOfRangeException>(()=>new UniformAnalogSource([1],1,double.NaN));
  Assert.Throws<ArgumentException>(()=>new UniformAnalogSource([double.NegativeInfinity]));
  using var empty=new UniformAnalogSource([]); Assert.Equal(0,empty.LowerBound(1)); empty.CopySamples(0,[]);
  Assert.Throws<ArgumentOutOfRangeException>(()=>empty.LowerBound(double.NaN));
 }
 [Fact] public void MappedLengthValidationAndLifetime()
 {
  var path=Path.GetTempFileName();
  try {
   File.WriteAllBytes(path,BitConverter.GetBytes(4d).Concat(BitConverter.GetBytes(double.NaN)).ToArray());
   Assert.Throws<ArgumentException>(()=>new MappedAnalogSource(path,3));
   using var source=new MappedAnalogSource(path,2,.25);
   Assert.Equal(4,source.Read(0)); var copy=new double[2];source.CopySamples(0,copy);Assert.True(double.IsNaN(copy[1]));
   Assert.Equal(1,source.LowerBound(.1)); source.Dispose(); Assert.Throws<ObjectDisposedException>(()=>source.CopySamples(0,copy));
  } finally {File.Delete(path);}
 }
}
public class EnvelopeTests
{
 [Fact] public void EveryOddRangeMatchesIndependentScan()
 {
  double[] data=Enumerable.Range(0,9177).Select(i=>i%17==0?double.NaN:(double)(i%113-60)).ToArray();data[64]=999;data[8192]=-999;
  using var source=new UniformAnalogSource(data);var index=new AnalogEnvelopeIndex(source);
  for(int a=0;a<data.Length;a+=113)for(int b=a;b<=data.Length;b+=197) AssertBucket(data,a,b,index.Query(a,b));
  AnalogBucket[] bins=new AnalogBucket[37]; Assert.Equal(37,index.WriteEnvelope(3,9175,bins));
  long previous=3;foreach(var bin in bins){Assert.Equal(previous,bin.Start);AssertBucket(data,(int)bin.Start,(int)bin.EndExclusive,bin);previous=bin.EndExclusive;}Assert.Equal(9175,previous);
  Assert.Equal(2,index.WriteEnvelope(0,2,bins));Assert.Equal(0,index.WriteEnvelope(0,0,bins));Assert.Equal(0,index.WriteEnvelope(0,2,[]));
  Assert.Throws<ArgumentOutOfRangeException>(()=>index.Query(-1,0));Assert.Throws<ArgumentOutOfRangeException>(()=>index.Query(1,0));Assert.Throws<ArgumentOutOfRangeException>(()=>index.Query(0,9999));
 }
 [Fact] public void ScalarAndSimdMatchIndependentOracle()
 {
  Gen.Int[0,1500].Sample(n=> {var r=new Random(n);double[] data=Enumerable.Range(0,n).Select(i=>i%7==0?double.NaN:r.NextDouble()*200-100).ToArray();
   var scalar=AnalogReduction.Reduce(data,false);var simd=AnalogReduction.Reduce(data,true);Assert.Equal(scalar,simd);AssertBucket(data,0,n,simd);
  },seed:"5646120509001",iter:100,threads:1);
 }
 [Fact] public void QueryAllocatesNothingAfterWarmup()
 {
  using var source=new UniformAnalogSource(new double[10000]);var index=new AnalogEnvelopeIndex(source);Measure(index); Assert.Equal(0,Measure(index)); Assert.True(Measure(index,true)>0);
 }
 private static object? escapedAllocation;
 [MethodImpl(MethodImplOptions.NoInlining)] static long Measure(AnalogEnvelopeIndex index,bool allocationControl=false){Span<AnalogBucket> bins=stackalloc AnalogBucket[128];var before=GC.GetAllocatedBytesForCurrentThread();if(allocationControl)escapedAllocation=new byte[123];for(int i=0;i<100;i++){index.Query(i,9999-i);index.WriteEnvelope(i,9999-i,bins);}return GC.GetAllocatedBytesForCurrentThread()-before;}
 static void AssertBucket(double[] data,int a,int b,AnalogBucket actual){var known=data[a..b].Where(x=>!double.IsNaN(x)).ToArray();Assert.Equal(a,actual.Start);Assert.Equal(b,actual.EndExclusive);Assert.Equal(b-a-known.Length,actual.UnknownCount); if(known.Length==0){Assert.True(double.IsNaN(actual.Minimum));Assert.True(double.IsNaN(actual.Maximum));}else{Assert.Equal(known.Min()==0?0:known.Min(),actual.Minimum);Assert.Equal(known.Max()==0?0:known.Max(),actual.Maximum);}}
}
