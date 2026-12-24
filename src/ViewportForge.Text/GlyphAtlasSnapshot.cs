namespace ViewportForge.Text;

/// <summary>An immutable copy of published atlas cells and metadata, independent of producer lifetime.</summary>
public sealed class GlyphAtlasSnapshot
{
    private readonly GlyphEntry[] entries;
    private readonly byte[] cells;
    internal GlyphAtlasSnapshot(ulong atlasId, int capacity, GlyphEntry[] entries, byte[] cells)
        => (AtlasId, Capacity, this.entries, this.cells) = (atlasId, capacity, entries, cells);
    /// <summary>Original cache incarnation.</summary>
    public ulong AtlasId { get; }
    /// <summary>Maximum cells in the source cache.</summary>
    public int Capacity { get; }
    /// <summary>Published cell count in this snapshot.</summary>
    public int Count => entries.Length;
    /// <summary>Returns checked immutable metadata.</summary>
    public GlyphEntry GetEntry(int index)
    {
        if ((uint)index >= (uint)entries.Length) throw new ArgumentOutOfRangeException(nameof(index));
        return entries[index];
    }
    /// <summary>Copies one 4096-byte padded cell, or leaves the destination untouched.</summary>
    public bool TryCopyCell(int index, Span<byte> destination)
    {
        if ((uint)index >= (uint)entries.Length || destination.Length < 4096) return false;
        cells.AsSpan(index * 4096, 4096).CopyTo(destination); return true;
    }
    /// <summary>Copies compact mask bytes after complete identity and size validation.</summary>
    public bool TryCopyMask(GlyphEntry entry, Span<byte> destination)
    {
        if (entry.AtlasId != AtlasId || (uint)entry.Index >= (uint)entries.Length ||
            entries[entry.Index] != entry || destination.Length < entry.Width * entry.Height) return false;
        for (int row = 0; row < entry.Height; row++)
            cells.AsSpan(entry.Index * 4096 + 65 + row * 64, entry.Width)
                .CopyTo(destination.Slice(row * entry.Width, entry.Width));
        return true;
    }
}
