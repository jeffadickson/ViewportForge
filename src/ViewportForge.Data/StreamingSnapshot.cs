namespace ViewportForge.Data;

/// <summary>
/// Immutable uniform stream reader and exact envelope. Managed blocks are shared by retained
/// snapshots; disposing any reader or its producer never invalidates another reader.
/// </summary>
public sealed class AnalogStreamSnapshot : IAnalogSource, IAnalogEnvelope
{
    private StreamingState? state;
    private readonly double interval;
    /// <summary>The stream's finite engineering time origin.</summary>
    public double TimeOrigin { get; }
    internal AnalogStreamSnapshot(StreamingState state, double interval, double origin)
    { this.state = state; this.interval = interval; TimeOrigin = origin; }
    private StreamingState Capture() => Volatile.Read(ref state) ?? throw new ObjectDisposedException(nameof(AnalogStreamSnapshot));
    /// <summary>Fixed committed sample count.</summary>
    public long Count => Capture().Count;
    /// <summary>Reachable sample storage; excludes managed headers and shared summary metadata.</summary>
    public long StorageBytes => Capture().Count * sizeof(double);
    /// <summary>This immutable reader is the envelope's source.</summary>
    public IAnalogSource Source => this;
    long IAnalogEnvelope.StorageBytes => Capture().SummaryBytes;

    /// <summary>Reads a committed sample, retaining the block throughout a disposal race.</summary>
    public double Read(long index)
    {
        var current = Capture();
        CheckIndex(index, current.Count);
        var block = current.FindBlock(index);
        return current.Blocks[block].Read(index - current.Starts[block]);
    }
    /// <summary>Copies across block boundaries without exposing mutable storage.</summary>
    public void CopySamples(long start, Span<double> destination)
    {
        var current = Capture();
        if (start < 0 || start > current.Count || destination.Length > current.Count - start) throw new ArgumentOutOfRangeException(nameof(start));
        var written = 0;
        while (written < destination.Length)
        {
            var block = current.FindBlock(start);
            var local = start - current.Starts[block];
            var count = (int)Math.Min(destination.Length - written, current.Blocks[block].Count - local);
            current.Blocks[block].CopySamples(local, destination.Slice(written, count));
            written += count; start += count;
        }
    }
    /// <summary>Gets a finite relative uniform offset without adding the potentially large origin.</summary>
    public double GetTimeOffset(long index)
    { var current = Capture(); CheckIndex(index, current.Count); return index * interval; }
    /// <summary>Returns the first index with an offset at least the finite argument.</summary>
    public long LowerBound(double offset)
    {
        var current = Capture();
        if (!double.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
        long low = 0, high = current.Count;
        // Binary search respects actual floating multiplication rounding at exact boundaries.
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (middle * interval < offset) low = middle + 1; else high = middle;
        }
        return low;
    }
    /// <summary>Queries exact partial block indexes and logarithmically many complete block summaries.</summary>
    public AnalogBucket Query(long start, long end)
    { var current = Capture(); CheckRange(start, end, current.Count); return current.Query(start, end); }
    /// <summary>Writes nonempty exact equal-index bins using Int128 partition products.</summary>
    public int WriteEnvelope(long start, long end, Span<AnalogBucket> output)
    {
        var current = Capture(); CheckRange(start, end, current.Count);
        var count = (int)Math.Min(end - start, output.Length);
        for (var i = 0; i < count; i++)
        {
            var low = start + (long)((Int128)(end - start) * i / count);
            var high = start + (long)((Int128)(end - start) * (i + 1) / count);
            output[i] = current.Query(low, high);
        }
        return count;
    }
    /// <summary>Releases this reader's references. Already active operations retain their own state reference.</summary>
    public void Dispose() => Interlocked.Exchange(ref state, null);
    private static void CheckIndex(long index, long count)
    { if (index < 0 || index >= count) throw new ArgumentOutOfRangeException(nameof(index)); }
    private static void CheckRange(long start, long end, long count)
    { if (start < 0 || end < start || end > count) throw new ArgumentOutOfRangeException(nameof(start)); }
}

// Each immutable state owns only metadata. Blocks/indexes are shared without mutation across states.
internal sealed class StreamingState
{
    internal static readonly StreamingState Empty = new([], [], [], 0, 0, 0);
    internal readonly StreamingBlock[] Blocks;
    internal readonly long[] Starts;
    private readonly AnalogBucket[] tree;
    private readonly int leafBase;
    internal readonly long Count;
    internal readonly long SummaryBytes;
    private StreamingState(StreamingBlock[] blocks, long[] starts, AnalogBucket[] tree, int leafBase, long count, long summaryBytes)
    { Blocks = blocks; Starts = starts; this.tree = tree; this.leafBase = leafBase; Count = count; SummaryBytes = summaryBytes; }
    internal StreamingState Append(StreamingBlock block)
    {
        var blocks = new StreamingBlock[Blocks.Length + 1]; Blocks.CopyTo(blocks, 0); blocks[^1] = block;
        var starts = new long[blocks.Length]; Starts.CopyTo(starts, 0); starts[^1] = Count;
        var size = 1; while (size < blocks.Length) size = checked(size * 2);
        var nodes = new AnalogBucket[checked(size * 2)];
        Array.Fill(nodes, EmptyBucket(0));
        long summaryBytes = nodes.LongLength * 40 + starts.LongLength * sizeof(long) + blocks.LongLength * IntPtr.Size;
        for (var i = 0; i < blocks.Length; i++)
        {
            var bucket = blocks[i].Summary;
            nodes[size + i] = bucket with { Start = starts[i], EndExclusive = starts[i] + blocks[i].Count };
            // The block also retains a cached AnalogBucket outside its index arrays.
            summaryBytes += blocks[i].SummaryBytes + 40;
        }
        for (var i = size - 1; i > 0; i--) nodes[i] = Combine(nodes[i * 2], nodes[i * 2 + 1]);
        return new StreamingState(blocks, starts, nodes, size, Count + block.Count, summaryBytes);
    }
    internal int FindBlock(long index)
    { var found = Array.BinarySearch(Starts, index); return found >= 0 ? found : ~found - 1; }
    internal AnalogBucket Query(long start, long end)
    {
        if (start == end) return EmptyBucket(start);
        var first = FindBlock(start); var last = FindBlock(end - 1);
        if (first == last) return Partial(first, start, end);
        var result = Partial(first, start, Starts[first] + Blocks[first].Count);
        var left = leafBase + first + 1; var right = leafBase + last;
        var suffix = EmptyBucket(end);
        while (left < right)
        {
            if ((left & 1) != 0) result = Combine(result, tree[left++]);
            if ((right & 1) != 0) suffix = Combine(tree[--right], suffix);
            left /= 2; right /= 2;
        }
        return Combine(Combine(result, suffix), Partial(last, Starts[last], end)) with { Start = start, EndExclusive = end };
    }
    private AnalogBucket Partial(int block, long start, long end)
    { var result = Blocks[block].Index.Query(start - Starts[block], end - Starts[block]); return result with { Start = start, EndExclusive = end }; }
    private static AnalogBucket EmptyBucket(long index) => new(index, index, double.NaN, double.NaN, 0);
    private static AnalogBucket Combine(AnalogBucket a, AnalogBucket b)
    {
        if (a.Start == a.EndExclusive) return b;
        if (b.Start == b.EndExclusive) return a;
        var min = double.IsNaN(a.Minimum) ? b.Minimum : double.IsNaN(b.Minimum) ? a.Minimum : Math.Min(a.Minimum, b.Minimum);
        var max = double.IsNaN(a.Maximum) ? b.Maximum : double.IsNaN(b.Maximum) ? a.Maximum : Math.Max(a.Maximum, b.Maximum);
        return new(a.Start, b.EndExclusive, min == 0 ? 0 : min, max == 0 ? 0 : max, a.UnknownCount + b.UnknownCount);
    }
}

// Private source adopts the one admitted copy; no caller can mutate it or dispose it separately.
internal sealed class StreamingBlock : IAnalogSource
{
    private readonly double[] samples;
    internal readonly AnalogEnvelopeIndex Index;
    internal readonly AnalogBucket Summary;
    internal long SummaryBytes => Index.StorageBytes;
    internal StreamingBlock(double[] samples)
    { this.samples = samples; Index = new AnalogEnvelopeIndex(this); Summary = Index.Query(0, Count); }
    public long Count => samples.Length;
    public double TimeOrigin => 0;
    public long StorageBytes => samples.LongLength * sizeof(double);
    public double Read(long index) => samples[checked((int)index)];
    public void CopySamples(long start, Span<double> destination) => samples.AsSpan(checked((int)start), destination.Length).CopyTo(destination);
    public double GetTimeOffset(long index) => index;
    public long LowerBound(double offset) => Math.Clamp((long)Math.Ceiling(offset), 0, Count);
    public void Dispose() { }
}
