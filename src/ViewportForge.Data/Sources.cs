using System.IO.MemoryMappedFiles;
namespace ViewportForge.Data;

internal static class AnalogValidation
{
    internal const long MaximumCount = 1_000_000_000;
    internal static void Range(long count, long start, long length) { if (start < 0 || length < 0 || start > count || length > count - start) throw new ArgumentOutOfRangeException(nameof(start)); }
    internal static void Uniform(long count, double interval, double origin) { if (count < 0 || count > MaximumCount) throw new ArgumentOutOfRangeException(nameof(count)); if (!double.IsFinite(interval) || interval <= 0 || !double.IsFinite((count == 0 ? 0 : count - 1) * interval)) throw new ArgumentOutOfRangeException(nameof(interval)); if (!double.IsFinite(origin)) throw new ArgumentOutOfRangeException(nameof(origin)); }
    internal static void Values(ReadOnlySpan<double> values) { foreach (double value in values) if (double.IsInfinity(value)) throw new ArgumentException("Infinite samples are invalid.", nameof(values)); }
    internal static void Offset(double offset) { if (!double.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset)); }
}
/// <summary>Copied immutable equally spaced samples. Disposal invalidates subsequent operations.</summary>
public sealed class UniformAnalogSource : IAnalogSource
{
    private readonly double[] values; private readonly double interval; private int disposed;
    /// <summary>Copies the values and validates finite positive spacing and finite origin.</summary>
    public UniformAnalogSource(ReadOnlySpan<double> values, double sampleInterval = 1, double timeOrigin = 0) { AnalogValidation.Uniform(values.Length, sampleInterval, timeOrigin); AnalogValidation.Values(values); this.values = values.ToArray(); interval = sampleInterval; TimeOrigin = timeOrigin; }
    /// <inheritdoc/>
    public long Count => values.LongLength;
    /// <inheritdoc/>
    public double TimeOrigin { get; }
    /// <inheritdoc/>
    public long StorageBytes => Count * sizeof(double);
    private void Check() => ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
    /// <inheritdoc/>
    public double Read(long index) { Check(); AnalogValidation.Range(Count, index, 1); return values[(int)index]; }
    /// <inheritdoc/>
    public void CopySamples(long start, Span<double> destination) { Check(); AnalogValidation.Range(Count, start, destination.Length); values.AsSpan((int)start, destination.Length).CopyTo(destination); }
    /// <inheritdoc/>
    public double GetTimeOffset(long index) { Check(); AnalogValidation.Range(Count, index, 1); return index * interval; }
    /// <inheritdoc/>
    public long LowerBound(double offset) { Check(); AnalogValidation.Offset(offset); long lo = 0, hi = Count; while (lo < hi) { long mid = lo + (hi - lo) / 2; if (mid * interval < offset) lo = mid + 1; else hi = mid; } return lo; }
    /// <inheritdoc/>
    public void Dispose() => Interlocked.Exchange(ref disposed, 1);
}
/// <summary>Copied immutable sample/offset pairs; duplicate offsets preserve source order.</summary>
public sealed class NonuniformAnalogSource : IAnalogSource
{
    private readonly double[] offsets, values; private int disposed;
    /// <summary>Copies equal-length arrays; offsets must be finite and nondecreasing.</summary>
    public NonuniformAnalogSource(ReadOnlySpan<double> offsets, ReadOnlySpan<double> values, double timeOrigin = 0) { AnalogValidation.Uniform(values.Length, 1, timeOrigin); if (offsets.Length != values.Length) throw new ArgumentException("Lengths differ.", nameof(offsets)); for (int i = 0; i < offsets.Length; i++) if (!double.IsFinite(offsets[i]) || (i > 0 && offsets[i] < offsets[i - 1])) throw new ArgumentException("Offsets must be finite and nondecreasing.", nameof(offsets)); AnalogValidation.Values(values); this.offsets = offsets.ToArray(); this.values = values.ToArray(); TimeOrigin = timeOrigin; }
    /// <inheritdoc/>
    public long Count => values.LongLength;
    /// <inheritdoc/>
    public double TimeOrigin { get; }
    /// <inheritdoc/>
    public long StorageBytes => Count * 2 * sizeof(double);
    private void Check() => ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
    /// <inheritdoc/>
    public double Read(long index) { Check(); AnalogValidation.Range(Count, index, 1); return values[(int)index]; }
    /// <inheritdoc/>
    public void CopySamples(long start, Span<double> destination) { Check(); AnalogValidation.Range(Count, start, destination.Length); values.AsSpan((int)start, destination.Length).CopyTo(destination); }
    /// <inheritdoc/>
    public double GetTimeOffset(long index) { Check(); AnalogValidation.Range(Count, index, 1); return offsets[(int)index]; }
    /// <inheritdoc/>
    public long LowerBound(double offset) { Check(); AnalogValidation.Offset(offset); long lo = 0, hi = Count; while (lo < hi) { long mid = lo + (hi - lo) / 2; if (offsets[(int)mid] < offset) lo = mid + 1; else hi = mid; } return lo; }
    /// <inheritdoc/>
    public void Dispose() => Interlocked.Exchange(ref disposed, 1);
}
/// <summary>Read-only values-only little-endian float64 mapping. A read lock protects every native borrow against disposal.</summary>
public sealed unsafe class MappedAnalogSource : IAnalogSource
{
    private readonly ReaderWriterLockSlim gate = new(); private MemoryMappedFile? map; private MemoryMappedViewAccessor? view; private byte* pointer; private readonly double interval; private bool disposed;
    /// <summary>Maps an exact-length file; rejects infinite samples before publishing the source. Writers are excluded while mapped.</summary>
    public MappedAnalogSource(string path, long count, double sampleInterval = 1, double timeOrigin = 0)
    {
        AnalogValidation.Uniform(count, sampleInterval, timeOrigin); if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Mapping requires a little-endian host."); Count = count; interval = sampleInterval; TimeOrigin = timeOrigin;
        FileStream? stream = null;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != StorageBytes) throw new ArgumentException("File length must equal count * sizeof(double).", nameof(path));
            if (count == 0) { stream.Dispose(); return; }
            map = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false); stream = null;
            view = map.CreateViewAccessor(0, StorageBytes, MemoryMappedFileAccess.Read); byte* raw = null; view.SafeMemoryMappedViewHandle.AcquirePointer(ref raw); pointer = raw + view.PointerOffset;
            for (long start = 0; start < count; start += 65536) AnalogValidation.Values(new ReadOnlySpan<double>((double*)pointer + start, (int)Math.Min(65536, count - start)));
        }
        catch { stream?.Dispose(); Release(); throw; }
    }
    /// <inheritdoc/>
    public long Count { get; }
    /// <inheritdoc/>
    public double TimeOrigin { get; }
    /// <summary>Mapped payload bytes; native mapping metadata and resident pages are not measured.</summary>
    public long StorageBytes => Count * sizeof(double);
    private void Check() => ObjectDisposedException.ThrowIf(disposed, this);
    /// <inheritdoc/>
    public double Read(long index) { gate.EnterReadLock(); try { Check(); AnalogValidation.Range(Count, index, 1); return ((double*)pointer)[index]; } finally { gate.ExitReadLock(); GC.KeepAlive(this); } }
    /// <inheritdoc/>
    public void CopySamples(long start, Span<double> destination) { gate.EnterReadLock(); try { Check(); AnalogValidation.Range(Count, start, destination.Length); if (!destination.IsEmpty) new ReadOnlySpan<double>((double*)pointer + start, destination.Length).CopyTo(destination); } finally { gate.ExitReadLock(); GC.KeepAlive(this); } }
    /// <inheritdoc/>
    public double GetTimeOffset(long index) { gate.EnterReadLock(); try { Check(); AnalogValidation.Range(Count, index, 1); return index * interval; } finally { gate.ExitReadLock(); } }
    /// <inheritdoc/>
    public long LowerBound(double offset) { gate.EnterReadLock(); try { Check(); AnalogValidation.Offset(offset); long lo = 0, hi = Count; while (lo < hi) { long mid = lo + (hi - lo) / 2; if (mid * interval < offset) lo = mid + 1; else hi = mid; } return lo; } finally { gate.ExitReadLock(); } }
    // A forgotten Dispose must still release the SafeHandle pointer reference. Explicit
    // KeepAlive after each native borrow prevents early JIT lifetime termination during a read.
    /// <summary>Releases the native pointer reference if explicit disposal was omitted.</summary>
    ~MappedAnalogSource() => Release();
    private void Release() { if (pointer != null) { view!.SafeMemoryMappedViewHandle.ReleasePointer(); pointer = null; } view?.Dispose(); map?.Dispose(); }
    /// <summary>Waits for active native reads, then unmaps. The synchronization gate stays usable for racing late callers.</summary>
    public void Dispose() { gate.EnterWriteLock(); try { if (disposed) return; disposed = true; Release(); GC.SuppressFinalize(this); } finally { gate.ExitWriteLock(); } }
}
