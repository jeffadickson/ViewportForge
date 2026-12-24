using CsCheck;
using ViewportForge.Text;
using Xunit;

namespace ViewportForge.TextTests;

public sealed class GlyphAtlasTests
{
    private static readonly GlyphKey Key = new(1, 2, 16);

    [Fact]
    public void CompactMaskIsOwnedAndDuplicatesNeverOverwrite()
    {
        using var atlas = new GlyphAtlas(1);
        byte[] source = [0, 17, 255, 81, 90, 42];
        Assert.Equal(TextStatus.Success, atlas.TryAdd(Key, 3, 2, -3, 5, source, out var entry));
        source.AsSpan().Fill(1);
        Assert.Equal(TextStatus.Success, atlas.TryAdd(Key, 1, 1, 0, 0, [99], out var duplicate));
        Assert.Equal(entry, duplicate);
        byte[] result = new byte[8];
        result.AsSpan().Fill(73);
        Assert.True(atlas.TryCopyMask(entry, result));
        Assert.Equal(new byte[] { 0, 17, 255, 81, 90, 42, 73, 73 }, result);
        Assert.Equal(1, atlas.Count);
        Assert.Equal(4096, atlas.StorageBytes);
        Assert.True(atlas.TryGet(Key, out var found));
        Assert.Equal(entry, found);
        Assert.Equal(TextStatus.CapacityExceeded, atlas.TryAdd(new(1, 3, 16), 1, 1, 0, 0, [1], out _));
    }

    [Fact]
    public void ForgedForeignAndUndersizedCopiesLeaveDestinationUntouched()
    {
        using var atlas = new GlyphAtlas();
        using var foreign = new GlyphAtlas();
        atlas.TryAdd(Key, 2, 1, 0, 1, [25, 82], out var entry);
        foreign.TryAdd(Key, 2, 1, 0, 1, [25, 82], out var other);
        GlyphEntry[] invalid = [other, entry with { AtlasId = 0 }, entry with { Index = -1 },
            entry with { Index = 1 }, entry with { Width = 1 }, entry with { Height = 2 },
            entry with { BearingX = 1 }, entry with { BearingY = 2 }];
        foreach (var item in invalid)
        {
            byte[] destination = [19, 19];
            Assert.False(atlas.TryCopyMask(item, destination));
            Assert.Equal(new byte[] { 19, 19 }, destination);
        }
        byte[] shortDestination = [19];
        Assert.False(atlas.TryCopyMask(entry, shortDestination));
        Assert.Equal((byte)19, shortDestination[0]);
    }

    [Theory]
    [InlineData(0, 1, 1, 1, 1, 0, 0, 1)]
    [InlineData(1, 0, 1, 1, 1, 0, 0, 1)]
    [InlineData(1, 1, 0, 1, 1, 0, 0, 1)]
    [InlineData(1, 1, 65, 1, 1, 0, 0, 1)]
    [InlineData(1, 1, 1, -1, 1, 0, 0, 0)]
    [InlineData(1, 1, 1, 63, 1, 0, 0, 63)]
    [InlineData(1, 1, 1, 1, 63, 0, 0, 63)]
    [InlineData(1, 1, 1, 0, 1, 0, 0, 0)]
    [InlineData(1, 1, 1, 1, 0, 0, 0, 0)]
    [InlineData(1, 1, 1, 1, 1, -65, 0, 1)]
    [InlineData(1, 1, 1, 1, 1, 0, 65, 1)]
    [InlineData(1, 1, 1, 1, 1, 0, 0, 0)]
    public void MalformedAdmissionIsAtomic(int face, int glyph, int size, int width, int height,
        int x, int y, int length)
    {
        using var atlas = new GlyphAtlas(1);
        Assert.Equal(TextStatus.InvalidInput, atlas.TryAdd(new((ulong)face, (ushort)glyph, size),
            width, height, x, y, new byte[length], out var entry));
        Assert.Equal(default, entry);
        Assert.Equal(0, atlas.Count);
    }

    [Fact]
    public void BoundedDimensionsRoundTripIndependentAlphaFixture() => Gen.Int[0, 62].Sample(width =>
    {
        int height = width == 0 ? 0 : 63 - width;
        byte[] expected = Enumerable.Range(0, width * height).Select(i => (byte)((i * 37 + width) % 256)).ToArray();
        using var atlas = new GlyphAtlas(2);
        Assert.Equal(TextStatus.Success, atlas.TryAdd(new(1, 1, 64), width, height, -64, 64, expected, out var entry));
        var actual = new byte[expected.Length];
        Assert.True(atlas.TryCopyMask(entry, actual));
        Assert.Equal(expected, actual);
    }, seed: "5646120504101", iter: 1000);

    [Fact]
    public void ConstructionAndDisposalBoundAllOperations()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlyphAtlas(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlyphAtlas(257));
        var atlas = new GlyphAtlas(256);
        Assert.Equal(256, atlas.Capacity);
        Assert.Equal(1048576, atlas.StorageBytes);
        atlas.Dispose();
        atlas.Dispose();
        Assert.Throws<ObjectDisposedException>(() => atlas.Capacity);
        Assert.Throws<ObjectDisposedException>(() => atlas.Count);
        Assert.Throws<ObjectDisposedException>(() => atlas.StorageBytes);
        Assert.Throws<ObjectDisposedException>(() => atlas.TryGet(Key, out _));
        Assert.Throws<ObjectDisposedException>(() => atlas.TryAdd(Key, 0, 0, 0, 0, [], out _));
        Assert.Throws<ObjectDisposedException>(() => atlas.TryCopyMask(default, []));
    }

    [Fact]
    public void WarmLookupCopyAndDuplicateAdmissionAllocateNothing()
    {
        using var atlas = new GlyphAtlas(1);
        byte[] alpha = [11, 22];
        byte[] destination = new byte[2];
        atlas.TryAdd(Key, 2, 1, 0, 0, alpha, out var entry);
        for (int i = 0; i < 1000; i++) Exercise();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) Exercise();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        void Exercise()
        {
            atlas.TryGet(Key, out _);
            atlas.TryCopyMask(entry, destination);
            atlas.TryAdd(Key, 2, 1, 0, 0, alpha, out _);
        }
    }

    [Fact]
    public void FullCapacityKeepsEveryCellIndependentIncludingLastRow()
    {
        using var atlas = new GlyphAtlas(256);
        for (ushort i = 1; i <= 256; i++)
        {
            byte[] mask = Enumerable.Range(0, 62 * 62).Select(p => (byte)(p + i)).ToArray();
            Assert.Equal(TextStatus.Success, atlas.TryAdd(new(1, i, 1), 62, 62, 64, -64, mask, out var entry));
            Assert.Equal(i - 1, entry.Index);
        }
        Assert.Equal(TextStatus.CapacityExceeded, atlas.TryAdd(new(1, 257, 1), 0, 0, 0, 0, [], out _));
        Assert.True(atlas.TryGet(new(1, 1, 1), out var first));
        byte[] untouched = [71];
        Assert.False(atlas.TryCopyMask(first with { Index = 256 }, untouched));
        Assert.Equal((byte)71, untouched[0]);
        for (ushort i = 1; i <= 256; i++)
        {
            Assert.True(atlas.TryGet(new(1, i, 1), out var entry));
            byte[] actual = new byte[62 * 62];
            Assert.True(atlas.TryCopyMask(entry, actual));
            Assert.Equal(Enumerable.Range(0, 62 * 62).Select(p => (byte)(p + i)), actual);
        }
        Assert.False(atlas.TryGet(new(1, 257, 1), out var missing));
        Assert.Equal(default, missing);
    }

    [Fact]
    public void MalformedDuplicateCannotBypassValidationOrChangeExistingMask()
    {
        using var atlas = new GlyphAtlas(1);
        Assert.Equal(TextStatus.Success, atlas.TryAdd(Key, 1, 1, 0, 0, [75], out var entry));
        Assert.Equal(TextStatus.InvalidInput, atlas.TryAdd(Key, 1, 1, 0, 0, [], out _));
        byte[] copy = [0];
        Assert.True(atlas.TryCopyMask(entry, copy));
        Assert.Equal((byte)75, copy[0]);
    }

    [Fact]
    public void ArbitraryMalformedKeysCannotPublish() => Gen.Int.Sample(size =>
    {
        using var atlas = new GlyphAtlas(1);
        Assert.Equal(TextStatus.InvalidInput, atlas.TryAdd(new(0, 1, size), 0, 0, 0, 0, [], out _));
        Assert.Equal(TextStatus.InvalidInput, atlas.TryAdd(new(1, 0, size), 0, 0, 0, 0, [], out _));
        if (size is < 1 or > 64)
            Assert.Equal(TextStatus.InvalidInput, atlas.TryAdd(new(1, 1, size), 0, 0, 0, 0, [], out _));
        Assert.Equal(0, atlas.Count);
    }, seed: "5646120504102", iter: 1000);

    [Fact]
    public void ConcurrentDuplicatePublicationAndCopiesRemainConsistent()
    {
        using var atlas = new GlyphAtlas(1);
        Parallel.For(0, 1000, _ =>
        {
            Assert.Equal(TextStatus.Success, atlas.TryAdd(Key, 3, 1, -1, 1, [0, 127, 255], out var entry));
            Assert.True(atlas.TryGet(Key, out var found));
            Assert.Equal(entry, found);
            byte[] actual = new byte[3];
            Assert.True(atlas.TryCopyMask(entry, actual));
            Assert.Equal(new byte[] { 0, 127, 255 }, actual);
        });
        Assert.Equal(1, atlas.Count);
    }
}
