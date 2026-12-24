using BenchmarkDotNet.Attributes;
using ViewportForge.Text;

/// <summary>CPU warm lookup and compact alpha copy, excluding shaping, native drawing and GPU work.</summary>
[MemoryDiagnoser]
public class GlyphCacheBenchmarks
{
    private GlyphAtlas atlas = null!;
    private byte[] destination = null!;
    private readonly GlyphKey key = new(1, 20, 24);

    /// <summary>Compact square ink dimensions within a padded 64-square cell.</summary>
    [Params(8, 62)] public int Side { get; set; }

    /// <summary>Allocates fixed cache and caller-owned destination outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        atlas = new GlyphAtlas();
        destination = new byte[Side * Side];
        Array.Fill(destination, (byte)173);
        if (atlas.TryAdd(key, Side, Side, -1, -20, destination, out _) != TextStatus.Success)
            throw new InvalidOperationException("Fixture admission failed");
    }

    /// <summary>Looks up an existing key and copies its immutable mask into reusable storage.</summary>
    [Benchmark]
    public byte LookupAndCopy()
    {
        if (!atlas.TryGet(key, out var entry) || !atlas.TryCopyMask(entry, destination))
            throw new InvalidOperationException("Warm cache lookup failed");
        return destination[0];
    }

    /// <summary>Retires the owned managed cache.</summary>
    [GlobalCleanup] public void Cleanup() => atlas.Dispose();
}
