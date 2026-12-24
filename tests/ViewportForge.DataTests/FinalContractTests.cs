using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;
public class FinalContractTests
{
 [Theory][InlineData(0,0)][InlineData(64,24)][InlineData(65,72)]
 public void IndexSummaryPayloadHasKnownSmallShapes(int count,long expected)
 {
  using var source=new UniformAnalogSource(new double[count]);var index=new AnalogEnvelopeIndex(source);Assert.Equal(expected,index.StorageBytes);Assert.Equal(count*8L,source.StorageBytes);
 }
 [Fact] public void IndexRejectsNullAndInvalidCustomCounts()
 {
  Assert.Throws<ArgumentNullException>(()=>new AnalogEnvelopeIndex(null!));
  Assert.Throws<ArgumentOutOfRangeException>(()=>new AnalogEnvelopeIndex(new CountSource(-1)));
  Assert.Throws<ArgumentOutOfRangeException>(()=>new AnalogEnvelopeIndex(new CountSource(1_000_000_001)));
 }
 [Fact] public async Task CancellationAtActualCommitBoundaryCannotPublishAndLaterAppendRecovers()
 {
  var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);int calls=0;
  await using var stream=new AnalogStream(1,10,0,3,2,async _=>{if(Interlocked.Increment(ref calls)==1){entered.SetResult();await release.Task;}});
  using var cancellation=new CancellationTokenSource();Assert.True(stream.TryEnqueue([11],cancellation.Token,out var first));await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
  cancellation.Cancel();release.SetResult();Assert.Equal(AppendOutcome.Cancelled,await first.WaitAsync(TimeSpan.FromSeconds(10)));using(var empty=stream.GetSnapshot())Assert.Equal(0,empty.Count);
  Assert.True(stream.TryEnqueue([13],default,out var next));Assert.Equal(AppendOutcome.Success,await next.WaitAsync(TimeSpan.FromSeconds(10)));using var current=stream.GetSnapshot();Assert.Equal(1,current.Count);Assert.Equal(13,current.Read(0));
 }
 [Fact] public async Task DisposalAtActualCommitBoundaryPreservesPriorReaderAndRejectsPreparedAppend()
 {
  var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);int calls=0;
  await using var stream=new AnalogStream(1,10,0,3,2,async _=>{if(Interlocked.Increment(ref calls)==2){entered.SetResult();await release.Task;}});
  stream.TryEnqueue([3],default,out var initial);Assert.Equal(AppendOutcome.Success,await initial);using var retained=stream.GetSnapshot();
  stream.TryEnqueue([5],default,out var next);await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));var stopped=stream.DisposeAsync().AsTask();release.SetResult();Assert.Equal(AppendOutcome.Cancelled,await next.WaitAsync(TimeSpan.FromSeconds(10)));await stopped.WaitAsync(TimeSpan.FromSeconds(10));
  Assert.Equal(1,retained.Count);Assert.Equal(3,retained.Read(0));Assert.Throws<ObjectDisposedException>(()=>stream.GetSnapshot());
 }
 private sealed class CountSource(long count):IAnalogSource
 {
  public long Count=>count;public double TimeOrigin=>0;public long StorageBytes=>0;
  public double Read(long index)=>throw new NotSupportedException();public void CopySamples(long start,Span<double> destination)=>throw new NotSupportedException();
  public double GetTimeOffset(long index)=>throw new NotSupportedException();public long LowerBound(double offset)=>throw new NotSupportedException();public void Dispose(){}
 }
}
