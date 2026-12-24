using ViewportForge.Data;
using CsCheck;
using Xunit;

namespace ViewportForge.DataTests;

public sealed class StreamingTests
{
    // Losing a committed block or sharing the caller's mutable array breaks this fixture.
    [Fact]
    public async Task AppendCopiesAndRetainsSnapshots()
    {
        await using var stream = new AnalogStream(0.25, 100, timeOrigin: 1e12);
        double[] input = [2, double.NaN, -4, -0.0];
        Assert.True(stream.TryEnqueue(input, default, out var append));
        Assert.Equal(AppendOutcome.Success, await append);
        input[0] = 999;
        using var old = stream.GetSnapshot();
        Assert.True(stream.TryEnqueue([8], default, out append));
        Assert.Equal(AppendOutcome.Success, await append);
        await stream.DisposeAsync();
        Assert.Equal(4, old.Count);
        Assert.Equal(2, old.Read(0));
        Assert.Equal(0.75, old.GetTimeOffset(3));
        Assert.Equal(1e12, old.TimeOrigin);
        Assert.Equal(new AnalogBucket(0, 4, -4, 2, 1), old.Query(0, 4));
    }

    [Fact]
    public async Task ReservationBoundsActiveAndQueuedCopies()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var stream = new AnalogStream(1, 10, 0, 3, 2, async token =>
        { entered.TrySetResult(); await release.Task.WaitAsync(token); });
        Assert.True(stream.TryEnqueue([1], default, out var first));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(stream.TryEnqueue([2], default, out var second));
        Assert.False(stream.TryEnqueue([99], default, out var busy));
        Assert.Equal(AppendOutcome.Busy, await busy);
        using (var before = stream.GetSnapshot()) Assert.Equal(0, before.Count);
        release.SetResult();
        Assert.Equal(AppendOutcome.Success, await first);
        Assert.Equal(AppendOutcome.Success, await second);
        using var snapshot = stream.GetSnapshot();
        Assert.Equal(new AnalogBucket(0, 2, 1, 2, 0), snapshot.Query(0, 2));
    }

    [Fact]
    public async Task CancellationBeforeCommitLeavesNoPartialBlockAndAllowsRecovery()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        await using var stream = new AnalogStream(1, 10, 0, 3, 2, async token =>
        { entered.TrySetResult(); await release.Task.WaitAsync(token); });
        Assert.True(stream.TryEnqueue([1, 2], cancellation.Token, out var append));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        cancellation.Cancel();
        Assert.Equal(AppendOutcome.Cancelled, await append);
        using (var empty = stream.GetSnapshot()) Assert.Equal(0, empty.Count);
        release.SetResult();
        Assert.True(stream.TryEnqueue([3], default, out append));
        Assert.Equal(AppendOutcome.Success, await append);
        using var snapshot = stream.GetSnapshot();
        Assert.Equal(3, snapshot.Read(0));
    }

    [Fact]
    public async Task CancellationAfterAcknowledgmentCannotUnpublishData()
    {
        using var cancellation = new CancellationTokenSource();
        await using var stream = new AnalogStream(1, 10);
        Assert.True(stream.TryEnqueue([4, 5], cancellation.Token, out var append));
        Assert.Equal(AppendOutcome.Success, await append);
        cancellation.Cancel();
        Assert.Equal(AppendOutcome.Success, await append);
        using var snapshot = stream.GetSnapshot();
        Assert.Equal(new AnalogBucket(0, 2, 4, 5, 0), snapshot.Query(0, 2));
    }

    [Fact]
    public async Task ShutdownAcknowledgesQueuedAndActiveRequestsAndRetainsReaders()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pause = false;
        var stream = new AnalogStream(1, 10, 0, 3, 2, async token =>
        { if (pause) { entered.TrySetResult(); await gate.Task.WaitAsync(token); } });
        Assert.True(stream.TryEnqueue([7], default, out var committed));
        Assert.Equal(AppendOutcome.Success, await committed);
        using var retained = stream.GetSnapshot();
        pause = true;
        Assert.True(stream.TryEnqueue([8], default, out var active));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(stream.TryEnqueue([9], default, out var queued));
        await stream.DisposeAsync();
        Assert.Equal(AppendOutcome.Cancelled, await active);
        Assert.Equal(AppendOutcome.Cancelled, await queued);
        Assert.Equal(7, retained.Read(0));
        Assert.False(stream.TryEnqueue([10], default, out var stopped));
        Assert.Equal(AppendOutcome.Disposed, await stopped);
        Assert.Throws<ObjectDisposedException>(() => stream.GetSnapshot());
        await stream.DisposeAsync();
    }

    [Fact]
    public async Task InvalidAndCapacityFailuresPreservePriorState()
    {
        await using var stream = new AnalogStream(1, 3, maxBlockSamples: 3);
        Assert.True(stream.TryEnqueue([1, 2], default, out var append));
        Assert.Equal(AppendOutcome.Success, await append);
        foreach (var invalid in new double[][] { [], [1, 2, 3, 4], [double.PositiveInfinity], [0, double.NegativeInfinity] })
        {
            Assert.False(stream.TryEnqueue(invalid, default, out var rejected));
            Assert.Equal(AppendOutcome.InvalidInput, await rejected);
        }
        Assert.True(stream.TryEnqueue([3, 4], default, out append));
        Assert.Equal(AppendOutcome.CapacityExceeded, await append);
        using (var old = stream.GetSnapshot()) Assert.Equal(new AnalogBucket(0, 2, 1, 2, 0), old.Query(0, 2));
        Assert.True(stream.TryEnqueue([double.NaN], default, out append));
        Assert.Equal(AppendOutcome.Success, await append);
        using var snapshot = stream.GetSnapshot();
        Assert.Equal(new AnalogBucket(0, 3, 1, 2, 1), snapshot.Query(0, 3));
    }

    [Fact]
    public async Task PreCancelledAdmissionDoesNotOwnOrPublishInput()
    {
        await using var stream = new AnalogStream(1, 3);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.False(stream.TryEnqueue([1], cancelled.Token, out var result));
        Assert.Equal(AppendOutcome.Cancelled, await result);
        using var snapshot = stream.GetSnapshot(); Assert.Equal(0, snapshot.Count);
    }

    [Fact]
    public async Task ProcessorFaultIsObservableAndDoesNotPoisonSubsequentWork()
    {
        var fail = true;
        await using var stream = new AnalogStream(1, 5, 0, 3, 2, _ =>
        { if (fail) throw new InvalidOperationException("injected boundary fault"); return ValueTask.CompletedTask; });
        Assert.True(stream.TryEnqueue([1], default, out var failed));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failed);
        using (var snapshot = stream.GetSnapshot()) Assert.Equal(0, snapshot.Count);
        fail = false;
        Assert.True(stream.TryEnqueue([2], default, out var append));
        Assert.Equal(AppendOutcome.Success, await append);
        using var recovered = stream.GetSnapshot(); Assert.Equal(2, recovered.Read(0));
    }

    [Fact]
    public void ConstructorRejectsUnboundedAndNonfiniteConfigurations()
    {
        foreach (var interval in new[] { 0, -1, double.NaN, double.PositiveInfinity })
            Assert.Throws<ArgumentOutOfRangeException>(() => new AnalogStream(interval, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalogStream(double.MaxValue, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalogStream(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalogStream(1, 1_000_000_001));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalogStream(1, 10, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalogStream(1, 10, maxBlockSamples: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalogStream(1, 10, maxBlockSamples: 65537));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalogStream(1, 10, maxQueuedBlocks: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalogStream(1, 10, maxQueuedBlocks: 65537));
    }

    [Fact]
    public async Task CrossBlockCopiesPartitionsAndTimeBoundsAreExact()
    {
        await using var stream = new AnalogStream(0.1, 20, maxBlockSamples: 3);
        foreach (double[] block in new double[][] { [3, double.NaN, -0.0], [8], [double.NaN, -2, 9] })
        { Assert.True(stream.TryEnqueue(block, default, out var result)); Assert.Equal(AppendOutcome.Success, await result); }
        using var snapshot = stream.GetSnapshot();
        double[] copy = new double[5]; snapshot.CopySamples(1, copy);
        Assert.Equal(new double[] { double.NaN, 0, 8, double.NaN, -2 }, copy);
        var bins = new AnalogBucket[3];
        Assert.Equal(3, snapshot.WriteEnvelope(0, 7, bins));
        Assert.Equal(new AnalogBucket(0, 2, 3, 3, 1), bins[0]);
        Assert.Equal(new AnalogBucket(2, 4, 0, 8, 0), bins[1]);
        Assert.Equal(new AnalogBucket(4, 7, -2, 9, 1), bins[2]);
        Assert.Equal(0, snapshot.WriteEnvelope(0, 7, []));
        Assert.Equal(0, snapshot.WriteEnvelope(7, 7, bins));
        Assert.Equal(0, snapshot.LowerBound(-1));
        Assert.Equal(7, snapshot.LowerBound(1));
        for (var i = 0; i < 7; i++) Assert.Equal(i, snapshot.LowerBound(snapshot.GetTimeOffset(i)));
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.Read(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.Read(7));
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetTimeOffset(7));
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.Query(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.Query(3, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.Query(0, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.CopySamples(6, new double[2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.LowerBound(double.NaN));
        Assert.Equal(56, snapshot.StorageBytes);
        Assert.True(((IAnalogEnvelope)snapshot).StorageBytes > 0);
        var empty = snapshot.Query(3, 3);
        Assert.True(double.IsNaN(empty.Minimum)); Assert.Equal(0, empty.UnknownCount);
        snapshot.Dispose();
        Assert.Throws<ObjectDisposedException>(() => snapshot.Read(0));
        Assert.Throws<ObjectDisposedException>(() => snapshot.Query(0, 0));
    }

    // Independent scalar oracle: removing an append, unknown, partial edge, or interior summary
    // changes an observed sample/range. Fixed replay text is included in CsCheck failure output.
    [Fact]
    public void RandomizedAppendOracle()
    {
        Gen.Int[1, 200].Sample(seed: "5646120509002", iter: 100, threads: 1, assert: length =>
        {
            var random = new Random(length * 7919);
            using var stream = new AnalogStream(0.125, 400, maxBlockSamples: 17);
            var oracle = new List<double>();
            while (oracle.Count < length)
            {
                var count = Math.Min(random.Next(1, 18), length - oracle.Count);
                var block = new double[count];
                for (var i = 0; i < count; i++) block[i] = random.Next(7) == 0 ? double.NaN : random.Next(-999, 1000);
                Assert.True(stream.TryEnqueue(block, default, out var append));
                Assert.Equal(AppendOutcome.Success, append.GetAwaiter().GetResult());
                oracle.AddRange(block);
                using var snapshot = stream.GetSnapshot();
                for (var trial = 0; trial < 20; trial++)
                {
                    var start = random.Next(oracle.Count + 1); var end = random.Next(start, oracle.Count + 1);
                    double min = double.NaN, max = double.NaN; long unknown = 0;
                    for (var i = start; i < end; i++)
                    {
                        var value = oracle[i];
                        if (double.IsNaN(value)) { unknown++; continue; }
                        if (double.IsNaN(min) || value < min) min = value;
                        if (double.IsNaN(max) || value > max) max = value;
                    }
                    Assert.Equal(new AnalogBucket(start, end, min, max, unknown), snapshot.Query(start, end));
                }
            }
        });
    }

    [Fact]
    public async Task ConcurrentReadersRemainValidWhileProducerAndSiblingRetire()
    {
        var stream = new AnalogStream(1, 100);
        for (var i = 0; i < 10; i++)
        { Assert.True(stream.TryEnqueue([i, double.NaN], default, out var append)); Assert.Equal(AppendOutcome.Success, await append); }
        using var retained = stream.GetSnapshot();
        var sibling = stream.GetSnapshot();
        var readers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var iteration = 0; iteration < 1000; iteration++)
                Assert.Equal(new AnalogBucket(0, 20, 0, 9, 10), retained.Query(0, 20));
        })).ToArray();
        sibling.Dispose(); await stream.DisposeAsync(); await Task.WhenAll(readers);
        Assert.Equal(9, retained.Read(18));
    }

    [Fact]
    public async Task EmptyAndAllUnknownSnapshotsAndSignedZerosKeepNumericConventions()
    {
        await using var stream = new AnalogStream(1, 1000, maxBlockSamples: 128);
        using (var empty = stream.GetSnapshot())
        {
            Assert.Equal(0, empty.LowerBound(0));
            Assert.Equal(new AnalogBucket(0, 0, double.NaN, double.NaN, 0), empty.Query(0, 0));
            empty.CopySamples(0, []);
            Assert.Equal(0, empty.WriteEnvelope(0, 0, new AnalogBucket[1]));
        }
        var unknown = Enumerable.Repeat(double.NaN, 128).ToArray();
        for (var i = 0; i < 5; i++)
        { Assert.True(stream.TryEnqueue(unknown, default, out var append)); Assert.Equal(AppendOutcome.Success, await append); }
        Assert.True(stream.TryEnqueue([-0.0, 0.0], default, out var final));
        Assert.Equal(AppendOutcome.Success, await final);
        using var snapshot = stream.GetSnapshot();
        Assert.Equal(new AnalogBucket(1, 639, double.NaN, double.NaN, 638), snapshot.Query(1, 639));
        var known = snapshot.Query(0, 642);
        Assert.Equal(640, known.UnknownCount);
        Assert.Equal(0, BitConverter.DoubleToInt64Bits(known.Minimum));
        Assert.Equal(0, BitConverter.DoubleToInt64Bits(known.Maximum));
        var bins = new AnalogBucket[8];
        Assert.Equal(2, snapshot.WriteEnvelope(640, 642, bins));
        Assert.Equal(new AnalogBucket(640, 641, 0, 0, 0), bins[0]);
        Assert.Equal(new AnalogBucket(641, 642, 0, 0, 0), bins[1]);
    }

    [Fact]
    public async Task WarmedEnvelopeQueriesAllocateNoManagedMemory()
    {
        await using var stream = new AnalogStream(1, 65536 * 8L);
        double[] block = Enumerable.Range(0, 65536).Select(i => (double)i).ToArray();
        for (var i = 0; i < 8; i++)
        { Assert.True(stream.TryEnqueue(block, default, out var append)); Assert.Equal(AppendOutcome.Success, await append); }
        using var snapshot = stream.GetSnapshot();
        for (var i = 0; i < 100; i++) _ = MeasureQueries(snapshot);
        var allocation = MeasureQueries(snapshot);
        Assert.Equal(0, allocation);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static long MeasureQueries(AnalogStreamSnapshot snapshot)
    {
        Span<AnalogBucket> bins = stackalloc AnalogBucket[100];
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) snapshot.WriteEnvelope(3, snapshot.Count - 7, bins);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public async Task SameReaderDisposalRaceReturnsValidDataOrExplicitDisposal()
    {
        await using var stream = new AnalogStream(1, 50000);
        double[] samples = Enumerable.Range(0, 50000).Select(i => (double)i).ToArray();
        Assert.True(stream.TryEnqueue(samples, default, out var append));
        Assert.Equal(AppendOutcome.Success, await append);
        using var snapshot = stream.GetSnapshot();
        using var barrier = new Barrier(9);
        var readers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            barrier.SignalAndWait();
            for (var i = 0; i < 100; i++)
            {
                try { Assert.Equal(new AnalogBucket(1, 49999, 1, 49998, 0), snapshot.Query(1, 49999)); }
                catch (ObjectDisposedException) { return; }
            }
        })).ToArray();
        barrier.SignalAndWait(); snapshot.Dispose();
        await Task.WhenAll(readers);
        using var independent = stream.GetSnapshot();
        Assert.Equal(49999, independent.Read(49999));
    }
}
