using BenchmarkDotNet.Attributes;
using ViewportForge.Data;

/// <summary>CPU-only exact integer-time 4096-bin queries; excludes setup, rendering and presentation.</summary>
[MemoryDiagnoser, ShortRunJob]
public class DigitalDataBenchmarks
{
    private DigitalEventSource source = null!;
    private DigitalEnvelopeIndex index = null!;
    private long cursor;
    /// <summary>Copied source size; mapped 100M qualification is a separate bounded-buffer probe.</summary>
    [Params(1_000_000, 10_000_000)] public int Transitions { get; set; }
    /// <summary>Builds canonical four-state bus transitions before measurement.</summary>
    [GlobalSetup] public void Setup()
    {
        var events = new DigitalEvent[Transitions];
        for (int i = 0; i < events.Length; i++) events[i] = new(long.MinValue + i, i % 31 == 0 ? new(0, 255, 0) : i % 37 == 0 ? new(0, 0, 255) : new((ulong)i & 255, 0, 0));
        source = new(events, 8, long.MinValue + Transitions - 1); index = new(source);
    }
    /// <summary>Pans through an eighth of the source, retaining state presence and exact transition counts.</summary>
    [Benchmark] public ulong Visible4096Bins()
    {
        long length = Transitions / 8; cursor = (cursor + 104729) % (Transitions - length); ulong checksum = 0;
        for (int i = 0; i < 4096; i++) { var result = index.Query(long.MinValue + cursor + length * i / 4096, (Int128)long.MinValue + cursor + length * (i + 1) / 4096); checksum ^= result.SeenOne + (ulong)result.TransitionCount; }
        return checksum;
    }
    /// <summary>Releases the source after measurement.</summary>
    [GlobalCleanup] public void Cleanup() => source.Dispose();
}
