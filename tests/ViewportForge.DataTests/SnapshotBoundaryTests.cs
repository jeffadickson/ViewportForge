using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;
public class SnapshotBoundaryTests
{
 [Fact] public async Task OverflowedCopyRangeReturnsArgumentErrorAndPreservesDestination()
 {
  await using var stream=new AnalogStream(1,3);stream.TryEnqueue([2],default,out var append);Assert.Equal(AppendOutcome.Success,await append);using var snapshot=stream.GetSnapshot();double[] destination=[99];
  Assert.Throws<ArgumentOutOfRangeException>(()=>snapshot.CopySamples(long.MaxValue,destination));Assert.Equal(99,destination[0]);
  Assert.Throws<ArgumentOutOfRangeException>(()=>snapshot.CopySamples(long.MinValue,destination));Assert.Throws<ArgumentOutOfRangeException>(()=>snapshot.CopySamples(2,[]));snapshot.CopySamples(1,[]);
 }
 [Fact] public async Task SummaryPayloadIncludesCachedBlockSummary()
 {
  await using var stream=new AnalogStream(1,3);stream.TryEnqueue([2],default,out var append);Assert.Equal(AppendOutcome.Success,await append);using var snapshot=stream.GetSnapshot();
  // Two top nodes + one start + one block reference + one leaf summary + one cached AnalogBucket.
  Assert.Equal(2*40+8+IntPtr.Size+24+40,((IAnalogEnvelope)snapshot).StorageBytes);Assert.Equal(8,((IAnalogSource)snapshot).StorageBytes);
 }
}
