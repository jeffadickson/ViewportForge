using System.Threading.Channels;

namespace ViewportForge.Data;

/// <summary>Final append acknowledgment; success means the block has been atomically published.</summary>
public enum AppendOutcome
{
    /// <summary>The entire block is visible in new snapshots.</summary>
    Success,
    /// <summary>Cancellation was observed before publication.</summary>
    Cancelled,
    /// <summary>The fixed total sample or retained-block budget would be exceeded.</summary>
    CapacityExceeded,
    /// <summary>The block is empty, oversized, or contains infinity.</summary>
    InvalidInput,
    /// <summary>The producer has stopped accepting work.</summary>
    Disposed,
    /// <summary>All bounded admission reservations are occupied; no input was copied.</summary>
    Busy
}

/// <summary>
/// Bounded single-consumer uniform analog acquisition. Admission reserves ownership before copying;
/// callers retry Busy explicitly rather than creating an unbounded queue of waiting input buffers.
/// </summary>
public sealed class AnalogStream : IAsyncDisposable, IDisposable
{
    private readonly object sync = new();
    private readonly Channel<Request> requests;
    private readonly CancellationTokenSource shutdown = new();
    private readonly Task worker;
    private readonly int maxBlockSamples;
    private readonly int maxQueuedBlocks;
    private readonly long maxSamples;
    private readonly int maxRetainedBlocks;
    private readonly double interval;
    private readonly double origin;
    private readonly Func<CancellationToken, ValueTask>? beforeCommit;
    private StreamingState state = StreamingState.Empty;
    private int reservations;
    private bool disposed;

    /// <summary>Creates a bounded stream. Interval is positive and finite; origin and all possible offsets must be finite. Retained metadata is limited independently of queued copies; maxRetainedBlocks is from 1 through 65536.</summary>
    public AnalogStream(double sampleInterval, long maxSamples, double timeOrigin = 0,
        int maxBlockSamples = 65536, int maxQueuedBlocks = 4, int maxRetainedBlocks = 65536)
        : this(sampleInterval, maxSamples, timeOrigin, maxBlockSamples, maxQueuedBlocks, maxRetainedBlocks, null) { }

    // The internal asynchronous boundary allows deterministic scheduler/cancellation qualification.
    internal AnalogStream(double sampleInterval, long maxSamples, double timeOrigin,
        int maxBlockSamples, int maxQueuedBlocks, Func<CancellationToken, ValueTask>? beforeCommit)
        : this(sampleInterval, maxSamples, timeOrigin, maxBlockSamples, maxQueuedBlocks, 65536, beforeCommit) { }

    private AnalogStream(double sampleInterval, long maxSamples, double timeOrigin,
        int maxBlockSamples, int maxQueuedBlocks, int maxRetainedBlocks, Func<CancellationToken, ValueTask>? beforeCommit)
    {
        if (!double.IsFinite(sampleInterval) || sampleInterval <= 0) throw new ArgumentOutOfRangeException(nameof(sampleInterval));
        if (maxSamples <= 0 || maxSamples > 1_000_000_000 || !double.IsFinite((maxSamples - 1) * sampleInterval))
            throw new ArgumentOutOfRangeException(nameof(maxSamples));
        if (!double.IsFinite(timeOrigin)) throw new ArgumentOutOfRangeException(nameof(timeOrigin));
        if (maxBlockSamples <= 0 || maxBlockSamples > 65536) throw new ArgumentOutOfRangeException(nameof(maxBlockSamples));
        if (maxQueuedBlocks <= 0 || maxQueuedBlocks > 65536) throw new ArgumentOutOfRangeException(nameof(maxQueuedBlocks));
        if (maxRetainedBlocks <= 0 || maxRetainedBlocks > 65536) throw new ArgumentOutOfRangeException(nameof(maxRetainedBlocks));
        this.maxRetainedBlocks = maxRetainedBlocks;
        interval = sampleInterval; origin = timeOrigin; this.maxSamples = maxSamples;
        this.maxBlockSamples = maxBlockSamples; this.maxQueuedBlocks = maxQueuedBlocks;
        this.beforeCommit = beforeCommit;
        requests = Channel.CreateBounded<Request>(new BoundedChannelOptions(maxQueuedBlocks)
        { SingleReader = true, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
        worker = Task.Run(ProcessAsync);
    }

    /// <summary>
    /// Reserves and copies one block. False means immediate rejection, with a completed outcome task.
    /// True transfers the copy to the worker; await acknowledgment before relying on publication.
    /// The reservation budget includes the active request as well as queued requests.
    /// </summary>
    public bool TryEnqueue(ReadOnlySpan<double> samples, CancellationToken cancellationToken, out Task<AppendOutcome> completion)
    {
        lock (sync)
        {
            if (disposed) return Reject(AppendOutcome.Disposed, out completion);
            if (cancellationToken.IsCancellationRequested) return Reject(AppendOutcome.Cancelled, out completion);
            if (samples.Length == 0 || samples.Length > maxBlockSamples) return Reject(AppendOutcome.InvalidInput, out completion);
            if (reservations == maxQueuedBlocks) return Reject(AppendOutcome.Busy, out completion);
            // Reservation is held while validating/copying, so even concurrent producers own only
            // maxQueuedBlocks copies. A rejected block cannot change published state.
            reservations++;
            try
            {
                foreach (var sample in samples)
                    if (double.IsInfinity(sample)) return RejectReserved(AppendOutcome.InvalidInput, out completion);
                var request = new Request(samples.ToArray(), cancellationToken);
                if (!requests.Writer.TryWrite(request)) return RejectReserved(AppendOutcome.Disposed, out completion);
                completion = request.Completion.Task;
                return true;
            }
            catch { reservations--; throw; }
        }
    }

    /// <summary>Acquires an independently disposable immutable reader retaining every committed block.</summary>
    public AnalogStreamSnapshot GetSnapshot()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return new AnalogStreamSnapshot(state, interval, origin);
        }
    }

    private static bool Reject(AppendOutcome outcome, out Task<AppendOutcome> completion)
    { completion = Task.FromResult(outcome); return false; }
    private bool RejectReserved(AppendOutcome outcome, out Task<AppendOutcome> completion)
    { reservations--; return Reject(outcome, out completion); }

    private async Task ProcessAsync()
    {
        await foreach (var request in requests.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            var outcome = AppendOutcome.Cancelled;
            Exception? failure = null;
            try
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token, request.Cancellation);
                linked.Token.ThrowIfCancellationRequested();
                StreamingState previous;
                lock (sync) previous = state;
                // Reject before reduction or metadata allocation. Only this single consumer appends.
                if (request.Samples.LongLength > maxSamples - previous.Count || previous.Blocks.Length >= maxRetainedBlocks) outcome = AppendOutcome.CapacityExceeded;
                else
                {
                    // Reduce only the incoming block; metadata never rereads old raw samples.
                    var block = new StreamingBlock(request.Samples);
                    var next = previous.Append(block);
                    // The test seam is the actual commit boundary: cancellation/disposal after
                    // preparation must still prevent publication, even if the hook ignores cancellation.
                    if (beforeCommit is not null) await beforeCommit(linked.Token).ConfigureAwait(false);
                    lock (sync)
                    {
                        if (!disposed && !request.Cancellation.IsCancellationRequested)
                        {
                            state = next;
                            outcome = AppendOutcome.Success;
                        }
                    }
                }
            }
            catch (OperationCanceledException) { outcome = AppendOutcome.Cancelled; }
            catch (Exception error)
            {
                // Unexpected processing faults are observable and do not poison subsequent requests.
                failure = error;
            }
            finally
            {
                lock (sync) reservations--;
                // Never consult cancellation after commit: accepted samples cannot be discarded.
                if (failure is null) request.Completion.TrySetResult(outcome);
                else request.Completion.TrySetException(failure);
            }
        }
    }

    /// <summary>Stops admission, cancels uncommitted work and observes the consumer. Existing snapshots remain valid.</summary>
    public async ValueTask DisposeAsync()
    {
        Stop();
        await worker.ConfigureAwait(false);
    }

    /// <summary>Synchronously stops and observes the consumer. Existing snapshots remain valid.</summary>
    public void Dispose()
    {
        Stop();
        worker.GetAwaiter().GetResult();
    }

    private void Stop()
    {
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            requests.Writer.TryComplete();
            // Release producer references; snapshots independently retain managed immutable arrays.
            state = StreamingState.Empty;
        }
        shutdown.Cancel();
    }

    private sealed record Request(double[] Samples, CancellationToken Cancellation)
    {
        internal TaskCompletionSource<AppendOutcome> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
