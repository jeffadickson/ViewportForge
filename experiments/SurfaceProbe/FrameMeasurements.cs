namespace ViewportForge.Experiments;

/// <summary>Bounded first-N desktop samples; excludes compositor/display and GPU timestamp claims.</summary>
internal sealed class FrameMeasurements
{
    private readonly double[] times;
    private readonly object sync = new();
    private int captured;
    private long total, allocations;
    internal FrameMeasurements(int capacity = 4096)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        times = new double[capacity];
    }
    internal void Add(double milliseconds, long bytes)
    {
        if (!double.IsFinite(milliseconds) || milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        lock (sync)
        {
            total++;
            if (captured == times.Length) return;
            times[captured++] = milliseconds; allocations += bytes;
        }
    }
    internal FrameSummary Summarize()
    {
        lock (sync)
        {
        if (captured == 0) return new(total, 0, 0, 0, 0, 0, 0);
        // Summary is outside the frame loop; sorting a copy leaves collection order intact.
        var sorted = times.AsSpan(0, captured).ToArray(); Array.Sort(sorted);
        double P(double p) => sorted[(int)Math.Ceiling(p * (captured - 1))];
        return new(total, captured, P(.5), P(.95), P(.99), sorted[^1], allocations / (double)captured);
        }
    }
    internal void Write(string boundary)
    {
        var s = Summarize();
        Console.WriteLine(FormattableString.Invariant($"desktop-timing boundary={boundary}; total={s.Total}; first-N={s.Captured}; p50={s.P50:F4}ms; p95={s.P95:F4}ms; p99={s.P99:F4}ms; worst-captured={s.WorstCaptured:F4}ms; managed-current-thread={s.BytesPerCapturedFrame:F2}B/frame; warmup=included; presentation-latency=unmeasured"));
    }
}
internal readonly record struct FrameSummary(long Total, int Captured, double P50, double P95, double P99, double WorstCaptured, double BytesPerCapturedFrame);
