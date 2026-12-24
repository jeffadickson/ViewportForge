using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;
public class ReductionTests
{
 [Fact] public void UnknownsZerosAndSpikeAreExact()
 {
  var result=AnalogReduction.Reduce([double.NaN,-0d,0d,-9,42,double.NaN]);
  Assert.Equal(new AnalogBucket(0,6,-9,42,2),result);
  Assert.Equal(0L,BitConverter.DoubleToInt64Bits(AnalogReduction.Reduce([-0d]).Minimum));
  Assert.True(double.IsNaN(AnalogReduction.Reduce([double.NaN]).Minimum));
  Assert.Throws<ArgumentException>(()=>AnalogReduction.Reduce([double.PositiveInfinity]));
 }
}
