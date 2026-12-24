using System.Runtime.InteropServices;
namespace ViewportForge.Data;

/// <summary>Four-state bus masks; unset bits represent zero. Validate against a source width.</summary>
[StructLayout(LayoutKind.Sequential, Size = 24)]
public readonly record struct DigitalValue(ulong Ones, ulong Unknown, ulong HighImpedance)
{
    /// <summary>Checks disjoint state masks and a width of one through 64 bits.</summary>
    public bool IsValid(int width) => width is >= 1 and <= 64 && ((Ones & Unknown) | (Ones & HighImpedance) | (Unknown & HighImpedance)) == 0 && ((Ones | Unknown | HighImpedance) & ~DigitalValidation.Mask(width)) == 0;
    /// <summary>Writes most significant bit first using 0, 1, X and Z; insufficient space writes nothing.</summary>
    public bool TryFormatBinary(int width, Span<char> destination, out int written)
    {
        if (!IsValid(width)) throw new ArgumentException("Invalid masks or width.", nameof(width));
        written = 0; if (destination.Length < width) return false;
        for (int i = 0; i < width; i++) { ulong bit = 1UL << (width - i - 1); destination[i] = (Ones & bit) != 0 ? '1' : (Unknown & bit) != 0 ? 'X' : (HighImpedance & bit) != 0 ? 'Z' : '0'; }
        written = width; return true;
    }
}
/// <summary>Exact integer tick and 24-byte four-state value; canonical disk records use little endian.</summary>
[StructLayout(LayoutKind.Sequential, Size = 32)]
public readonly record struct DigitalEvent(long Tick, DigitalValue Value);
/// <summary>Immutable canonical events with an inclusive held-value extent. Callers own disposal.</summary>
public interface IDigitalSource : IDisposable
{
    /// <summary>Canonical event count.</summary>
    long Count { get; }
    /// <summary>Bus width in bits, one through 64.</summary>
    int Width { get; }
    /// <summary>First represented tick, inclusive.</summary>
    long FirstTick { get; }
    /// <summary>Last represented tick, inclusive.</summary>
    long LastTick { get; }
    /// <summary>Payload storage bytes, excluding native bookkeeping.</summary>
    long StorageBytes { get; }
    /// <summary>Returns a canonical event by index.</summary>
    DigitalEvent GetEvent(long index);
    /// <summary>Copies a validated event range into caller storage.</summary>
    void CopyEvents(long start, Span<DigitalEvent> destination);
    /// <summary>Returns the first index whose tick is strictly greater than tick.</summary>
    long UpperBound(long tick);
    /// <summary>Returns held state inside the extent, or false outside it.</summary>
    bool TryGetValue(long tick, out DigitalValue value);
}
internal static class DigitalValidation
{
    internal static ulong Mask(int width) => width == 64 ? ulong.MaxValue : (1UL << width) - 1;
    internal static void Metadata(long count, int width) { if (count < 1 || count > 1_000_000_000) throw new ArgumentOutOfRangeException(nameof(count)); if (width is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(width)); }
    internal static void Range(long count, long start, long length) { if (start < 0 || length < 0 || start > count || length > count - start) throw new ArgumentOutOfRangeException(nameof(start)); }
}
/// <summary>Copied events; duplicate ticks are last-wins before adjacent-state compression.</summary>
public sealed class DigitalEventSource : IDigitalSource
{
    private readonly DigitalEvent[] events; private int disposed;
    /// <summary>Copies nonempty nondecreasing input with valid masks and an inclusive last tick.</summary>
    public DigitalEventSource(ReadOnlySpan<DigitalEvent> events, int width, long lastTick)
    {
        DigitalValidation.Metadata(events.Length,width); Width=width; LastTick=lastTick;
        for (int i=0;i<events.Length;i++) if (!events[i].Value.IsValid(width) || (i>0 && events[i].Tick<events[i-1].Tick)) throw new ArgumentException("Events must be ordered and valid.",nameof(events));
        if (lastTick<events[^1].Tick) throw new ArgumentOutOfRangeException(nameof(lastTick));
        var result=new List<DigitalEvent>();
        for (int i=0;i<events.Length;) { int end=i+1; while(end<events.Length && events[end].Tick==events[i].Tick) end++; var item=events[end-1]; if(result.Count==0 || result[^1].Value!=item.Value) result.Add(item); i=end; }
        this.events=result.ToArray();
    }
    /// <inheritdoc/>
    public long Count=>events.LongLength;
    /// <inheritdoc/>
    public int Width {get;}
    /// <inheritdoc/>
    public long FirstTick=>events[0].Tick;
    /// <inheritdoc/>
    public long LastTick {get;}
    /// <inheritdoc/>
    public long StorageBytes=>Count*32;
    private void Check()=>ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed)!=0,this);
    /// <inheritdoc/>
    public DigitalEvent GetEvent(long index) {Check();DigitalValidation.Range(Count,index,1);return events[(int)index];}
    /// <inheritdoc/>
    public void CopyEvents(long start,Span<DigitalEvent> destination){Check();DigitalValidation.Range(Count,start,destination.Length);events.AsSpan((int)start,destination.Length).CopyTo(destination);}
    /// <inheritdoc/>
    public long UpperBound(long tick){Check();long lo=0,hi=Count;while(lo<hi){long mid=lo+(hi-lo)/2;if(events[(int)mid].Tick<=tick)lo=mid+1;else hi=mid;}return lo;}
    /// <inheritdoc/>
    public bool TryGetValue(long tick,out DigitalValue value){Check();value=default;if(tick<FirstTick || tick>LastTick)return false;value=events[(int)UpperBound(tick)-1].Value;return true;}
    /// <inheritdoc/>
    public void Dispose()=>Interlocked.Exchange(ref disposed,1);
}
