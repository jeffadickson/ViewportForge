using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;

/// <summary>Retained metadata has a distinct budget from queued requests and retained sample payload.</summary>
public class RetainedBlockBudgetTests
{
 [Fact]
 public async Task TinyBlocksReachRetainedBlockBudgetWithoutChangingCommittedSnapshots()
 {
  await using var stream=new AnalogStream(1,20,maxBlockSamples:1,maxQueuedBlocks:4,maxRetainedBlocks:2);
  Assert.True(stream.TryEnqueue([7],default,out var first));Assert.Equal(AppendOutcome.Success,await first);
  using var old=stream.GetSnapshot();
  Assert.True(stream.TryEnqueue([9],default,out var second));Assert.Equal(AppendOutcome.Success,await second);
  stream.TryEnqueue([11],default,out var third);Assert.Equal(AppendOutcome.CapacityExceeded,await third);
  using var current=stream.GetSnapshot();Assert.Equal(2,current.Count);Assert.Equal(7,current.Read(0));Assert.Equal(9,current.Read(1));
  Assert.Equal(new AnalogBucket(0,2,7,9,0),current.Query(0,2));Assert.Equal(1,old.Count);Assert.Equal(7,old.Read(0));
  stream.TryEnqueue([13],default,out var fourth);Assert.Equal(AppendOutcome.CapacityExceeded,await fourth);
 }
 [Fact]
 public void RetainedBudgetMustBePositiveAndBounded()
 {
  Assert.Throws<ArgumentOutOfRangeException>(()=>new AnalogStream(1,20,maxRetainedBlocks:0));
  Assert.Throws<ArgumentOutOfRangeException>(()=>new AnalogStream(1,20,maxRetainedBlocks:-1));
  Assert.Throws<ArgumentOutOfRangeException>(()=>new AnalogStream(1,20,maxRetainedBlocks:65537));
 }
}
