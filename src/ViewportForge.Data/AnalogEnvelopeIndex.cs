using System.Numerics;
namespace ViewportForge.Data;
/// <summary>Exact immutable 64-sample leaf hierarchy borrowing a source that must outlive it.</summary>
public sealed class AnalogEnvelopeIndex : IAnalogEnvelope
{
    private const int BlockSize = 64;
    private readonly Summary[][] levels;
    private readonly record struct Summary(double Minimum, double Maximum, long UnknownCount)
    {
        internal static Summary Empty => new(double.NaN, double.NaN, 0);
        internal static Summary From(AnalogBucket bucket) => new(bucket.Minimum, bucket.Maximum, bucket.UnknownCount);
        internal static Summary Merge(Summary a, Summary b) => new(double.IsNaN(a.Minimum) ? b.Minimum : double.IsNaN(b.Minimum) ? a.Minimum : Math.Min(a.Minimum, b.Minimum), double.IsNaN(a.Maximum) ? b.Maximum : double.IsNaN(b.Maximum) ? a.Maximum : Math.Max(a.Maximum, b.Maximum), a.UnknownCount + b.UnknownCount);
    }
    /// <summary>Builds summaries using bounded copied chunks. Cancellation never publishes a partial index.</summary>
    public AnalogEnvelopeIndex(IAnalogSource source, bool useSimd = true, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source); AnalogValidation.Range(AnalogValidation.MaximumCount, 0, source.Count); Source = source; cancellationToken.ThrowIfCancellationRequested();
        int leafCount = (int)((source.Count + BlockSize - 1) / BlockSize); var list = new List<Summary[]>(); var leaves = new Summary[leafCount];
        // One source dispatch per chunk, rather than per sample, also amortizes mapped read locks.
        var chunk = new double[(int)Math.Min(65536, source.Count)];
        for (long start = 0; start < source.Count; start += chunk.Length) { cancellationToken.ThrowIfCancellationRequested(); int count = (int)Math.Min(chunk.Length, source.Count - start); source.CopySamples(start, chunk.AsSpan(0, count)); for (int offset = 0; offset < count; offset += BlockSize) leaves[(int)((start + offset) / BlockSize)] = Summary.From(AnalogReduction.Reduce(chunk.AsSpan(offset, Math.Min(BlockSize, count - offset)), useSimd)); }
        list.Add(leaves); StorageBytes = (long)leaves.Length * 24;
        while (leaves.Length > 1) { cancellationToken.ThrowIfCancellationRequested(); var next = new Summary[(leaves.Length + 1) / 2]; for (int i = 0; i < next.Length; i++) { if ((i & 4095) == 0) cancellationToken.ThrowIfCancellationRequested(); next[i] = 2 * i + 1 < leaves.Length ? Summary.Merge(leaves[2 * i], leaves[2 * i + 1]) : leaves[2 * i]; } list.Add(next); StorageBytes += (long)next.Length * 24; leaves = next; }
        levels = list.ToArray();
    }
    /// <inheritdoc/>
    public IAnalogSource Source { get; }
    /// <summary>Summary payload bytes, excluding arrays/object headers and the borrowed source.</summary>
    public long StorageBytes { get; }
    /// <inheritdoc/>
    public AnalogBucket Query(long start, long end)
    {
        AnalogValidation.Range(Source.Count, start, end - start); Summary total = Summary.Empty; long cursor = start;
        // At most two partial leaves are read. Interior spans use the largest aligned subtree.
        Span<double> scratch = stackalloc double[BlockSize];
        if (cursor < end && cursor % BlockSize != 0) { int count = (int)Math.Min(end - cursor, BlockSize - cursor % BlockSize); Source.CopySamples(cursor, scratch[..count]); total = Summary.From(AnalogReduction.Reduce(scratch[..count])); cursor += count; }
        long fullEnd = end / BlockSize;
        while (cursor / BlockSize < fullEnd) { long block = cursor / BlockSize; long available = fullEnd - block; int level = BitOperations.Log2((ulong)available); if (block != 0) level = Math.Min(level, BitOperations.TrailingZeroCount((ulong)block)); total = Summary.Merge(total, levels[level][(int)(block >> level)]); cursor += (1L << level) * BlockSize; }
        if (cursor < end) { int count = (int)(end - cursor); Source.CopySamples(cursor, scratch[..count]); total = Summary.Merge(total, Summary.From(AnalogReduction.Reduce(scratch[..count]))); }
        return new(start, end, total.Minimum, total.Maximum, total.UnknownCount);
    }
    /// <inheritdoc/>
    public int WriteEnvelope(long start, long end, Span<AnalogBucket> output)
    {
        AnalogValidation.Range(Source.Count, start, end - start); int count = (int)Math.Min(end - start, output.Length);
        // Int128 products preserve partition boundaries without overflow or floating-point rounding.
        for (int i = 0; i < count; i++) { long a = start + (long)((Int128)(end - start) * i / count); long b = start + (long)((Int128)(end - start) * (i + 1) / count); output[i] = Query(a, b); }
        return count;
    }
}
