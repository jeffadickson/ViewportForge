using CsCheck;
using ViewportForge.Experiments;
using Xunit;
namespace ViewportForge.Tests;
// Serialize this fixture's process-wide native-state balance observations.
[CollectionDefinition("NativeCompletion", DisableParallelization = true)]
public sealed class NativeCompletionCollection { }
[Collection("NativeCompletion")]
public sealed class NativeCompletionTests
{
    [Fact]
    public unsafe void CompletionPublishesStatusAndSupportsReuse()
    {
        var baseline = NativeCompletion.LiveStates;
        using (var owner = new NativeCompletion())
        {
            for (var i = 0; i < 100; i++) { var pointer = owner.Begin(); NativeCompletion.Complete(pointer, i); Assert.Equal(i, owner.Take()); }
        }
        Assert.Equal(baseline, NativeCompletion.LiveStates);
    }
    [Fact]
    public unsafe void LateCallbackRemainsValidAfterOwnerDisposal()
    {
        var baseline = NativeCompletion.LiveStates;
        var owner = new NativeCompletion(); var pointer = owner.Begin(); owner.Dispose(); owner.Dispose();
        Assert.Equal(baseline + 1, NativeCompletion.LiveStates);
        NativeCompletion.Complete(pointer, 42);
        Assert.Equal(baseline, NativeCompletion.LiveStates);
        Assert.Throws<ObjectDisposedException>(() => owner.Begin());
    }
    [Fact]
    public unsafe void RejectsOverlapAndPrematureConsumption()
    {
        using var owner = new NativeCompletion();
        Assert.Throws<InvalidOperationException>(() => owner.Take());
        var pointer = owner.Begin();
        Assert.Throws<InvalidOperationException>(() => owner.Begin());
        Assert.Throws<InvalidOperationException>(() => owner.Take());
        NativeCompletion.Complete(pointer, 7); Assert.Equal(7, owner.Take());
        Assert.Throws<InvalidOperationException>(() => owner.Take());
    }
    [Fact]
    public unsafe void DisposalBeforeStartAndRepeatedDisposalAreSafe()
    {
        var baseline = NativeCompletion.LiveStates;
        var owner = new NativeCompletion(); owner.Dispose(); owner.Dispose();
        Assert.Equal(baseline, NativeCompletion.LiveStates);
        Assert.Throws<ObjectDisposedException>(() => owner.Begin());
        Assert.Throws<ObjectDisposedException>(() => owner.Take());
        Assert.Throws<ObjectDisposedException>(() => owner.Take(out _));
    }
    [Fact]
    public unsafe void HandleResultsRequireExplicitOwnershipTransfer()
    {
        using var owner = new NativeCompletion();
        var pointer = owner.Begin(NativeResultKind.Adapter);
        NativeCompletion.Complete(pointer, 17);
        Assert.Throws<InvalidOperationException>(() => owner.Take());
        Assert.Equal(17, owner.Take(out var value)); Assert.Equal((nuint)0, value);
    }
    [Fact] public unsafe void NullCallbackUserdataIsRejected() => Assert.Throws<ArgumentNullException>(() => NativeCompletion.Complete(null, 0));
    [Fact]
    public async Task DisposalCanRaceWithCompletion()
    {
        var baseline = NativeCompletion.LiveStates;
        for (var i = 0; i < 2000; i++)
        {
            var owner = new NativeCompletion(); nint address; unsafe { address = (nint)owner.Begin(); }
            var callback = Task.Run(() => { unsafe { NativeCompletion.Complete((void*)address, 23); } });
            owner.Dispose(); await callback;
        }
        Assert.Equal(baseline, NativeCompletion.LiveStates);
    }
    [Fact]
    public unsafe void GeneratedStatusesSurviveOwnershipTransfer()
    {
        var baseline = NativeCompletion.LiveStates;
        CsCheck.Gen.Int.Sample(status =>
        {
            using var owner = new NativeCompletion();
            NativeCompletion.Complete(owner.Begin(), status);
            Assert.Equal(status, owner.Take());
        }, seed: "1234567890123", iter: 10000);
        Assert.Equal(baseline, NativeCompletion.LiveStates);
    }
    [Fact]
    public unsafe void TimeoutCleanupPreservesOriginalFailureAndAllowsLateCallback()
    {
        var baseline = NativeCompletion.LiveStates;
        var owner = new NativeCompletion(); var pointer = owner.Begin();
        Assert.True(owner.HasPending);
        Action timeout = () => { try { throw new TimeoutException("original wait"); } finally { owner.Dispose(); } };
        Assert.Throws<TimeoutException>(timeout);
        NativeCompletion.Complete(pointer, 31);
        Assert.Equal(baseline, NativeCompletion.LiveStates);
        Assert.False(owner.HasPending);
    }
    [Fact]
    public unsafe void CompletedUnconsumedResultRemainsPending()
    {
        using var owner = new NativeCompletion(); NativeCompletion.Complete(owner.Begin(), 9);
        Assert.True(owner.HasPending); Assert.Equal(9, owner.Take()); Assert.False(owner.HasPending);
    }
}