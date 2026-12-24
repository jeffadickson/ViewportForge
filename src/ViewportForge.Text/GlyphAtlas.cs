namespace ViewportForge.Text;

/// <summary>Describes a bounded text preparation outcome.</summary>
public enum TextStatus
{
    /// <summary>The operation succeeded.</summary>
    Success,
    /// <summary>The request violates the input contract.</summary>
    InvalidInput,
    /// <summary>The fixed cache cannot admit another glyph.</summary>
    CapacityExceeded,
    /// <summary>The pinned face does not contain a requested glyph.</summary>
    MissingGlyph,
    /// <summary>The requested raster cannot be represented.</summary>
    Unsupported
}

/// <summary>Identifies a face, glyph and integer physical pixel size.</summary>
public readonly record struct GlyphKey(ulong FaceId, ushort GlyphIndex, int PixelSize);

/// <summary>Identifies an immutable compact mask and its baseline bearings in physical pixels.</summary>
public readonly record struct GlyphEntry(ulong AtlasId, int Index, int Width, int Height, int BearingX, int BearingY);

/// <summary>Owns bounded, append-only monochrome masks; internal storage never escapes.</summary>
public sealed class GlyphAtlas : IDisposable
{
    private const int CellSide = 64;
    private const int CellBytes = CellSide * CellSide;
    private static long nextAtlasId;
    private readonly object gate = new();
    private readonly int capacity;
    private readonly byte[] storage;
    private readonly GlyphEntry[] entries;
    private readonly Dictionary<GlyphKey, GlyphEntry> lookup;
    private readonly ulong atlasId;
    private bool disposed;

    /// <summary>Creates a cache of one to 256 fixed 64 by 64 cells.</summary>
    public GlyphAtlas(int capacity = 256)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(capacity, 256);
        this.capacity = capacity;
        storage = new byte[checked(capacity * CellBytes)];
        entries = new GlyphEntry[capacity];
        lookup = new Dictionary<GlyphKey, GlyphEntry>(capacity);
        // Positive incarnations are unique within the supported process lifetime
        // of at most long.MaxValue creations; signed counter exhaustion rejects creation.
        long id = Interlocked.Increment(ref nextAtlasId);
        if (id <= 0) throw new InvalidOperationException("Atlas incarnation space exhausted.");
        atlasId = (ulong)id;
    }
    /// <summary>Gets the number of preallocated cells.</summary>
    public int Capacity { get { lock (gate) { ThrowIfDisposed(); return capacity; } } }
    /// <summary>Gets the number of published immutable entries.</summary>
    public int Count { get { lock (gate) { ThrowIfDisposed(); return lookup.Count; } } }
    /// <summary>Gets the preallocated alpha payload size, excluding metadata.</summary>
    public int StorageBytes { get { lock (gate) { ThrowIfDisposed(); return storage.Length; } } }
    /// <summary>Finds an immutable entry without allocating.</summary>
    public bool TryGet(GlyphKey key, out GlyphEntry entry)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            return lookup.TryGetValue(key, out entry);
        }
    }
    /// <summary>Validates and copies a compact alpha mask, or returns the existing valid key.</summary>
    public TextStatus TryAdd(GlyphKey key, int width, int height, int bearingX, int bearingY,
        ReadOnlySpan<byte> alpha, out GlyphEntry entry)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            entry = default;
            // Validate even duplicates: malformed requests never succeed by cache accident.
            if (key.FaceId == 0 || key.GlyphIndex == 0 || key.PixelSize is < 1 or > 64 ||
                width is < 0 or > 62 || height is < 0 or > 62 ||
                (width == 0) != (height == 0) || bearingX is < -64 or > 64 ||
                bearingY is < -64 or > 64 || alpha.Length != width * height)
                return TextStatus.InvalidInput;
            if (lookup.TryGetValue(key, out entry)) return TextStatus.Success;
            if (lookup.Count == capacity) return TextStatus.CapacityExceeded;

            int index = lookup.Count;
            int offset = checked(index * CellBytes + CellSide + 1);
            // Each fresh zeroed cell retains a transparent one-pixel border. No cell is reused.
            for (int row = 0; row < height; row++)
                alpha.Slice(row * width, width).CopyTo(storage.AsSpan(offset + row * CellSide, width));
            entry = new GlyphEntry(atlasId, index, width, height, bearingX, bearingY);
            entries[index] = entry;
            lookup.Add(key, entry);
            return TextStatus.Success;
        }
    }
    /// <summary>Copies compact alpha bytes; rejection leaves every destination byte untouched.</summary>
    public bool TryCopyMask(GlyphEntry entry, Span<byte> destination)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            // Complete identity validation precedes arithmetic and any destination write.
            if (entry.AtlasId != atlasId || (uint)entry.Index >= (uint)lookup.Count ||
                entries[entry.Index] != entry || destination.Length < entry.Width * entry.Height)
                return false;
            int offset = checked(entry.Index * CellBytes + CellSide + 1);
            for (int row = 0; row < entry.Height; row++)
                storage.AsSpan(offset + row * CellSide, entry.Width)
                    .CopyTo(destination.Slice(row * entry.Width, entry.Width));
            return true;
        }
    }
    /// <summary>Rejects further operations; repeated disposal is harmless.</summary>
    public void Dispose()
    {
        lock (gate) disposed = true;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);

    /// <summary>Copies only published immutable cells; the result survives this cache's disposal.</summary>
    public GlyphAtlasSnapshot CreateSnapshot()
    {
        lock (gate)
        {
            ThrowIfDisposed();
            return new(atlasId, capacity, entries.AsSpan(0, lookup.Count).ToArray(),
                storage.AsSpan(0, lookup.Count * CellBytes).ToArray());
        }
    }
}
