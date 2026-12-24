using ViewportForge.Engineering;
using Xunit;
using CsCheck;
namespace ViewportForge.EngineeringTests;

public sealed class ModelTests
{
    [Fact]
    public void StorageAccountingIncludesEverySummaryLevel()
    {
        foreach (int count in new[] { 0, 1, 63, 64, 65, 127, 128, 129, 1_000_000 })
        {
            long nodes = 0;
            int levelCount = (count + 63) / 64;
            while (levelCount > 0)
            {
                nodes += levelCount;
                if (levelCount == 1)
                    break;
                levelCount = (levelCount + 1) / 2;
            }
            Assert.Equal(count * 8L + nodes * 24L, new UniformWaveform(new double[count]).StorageBytes);
        }
    }
    [Fact]
    public void DeepOddHierarchyMatchesIndependentReference()
    {
        var random = new Random(0x123456);
        var input = Enumerable.Range(0, 16_385).Select(_ => random.NextDouble() * 200 - 100).ToArray();
        var waveform = new UniformWaveform(input);
        var output = new EnvelopeBucket[1];
        for (int start = 0; start < 512; start += 17)
            for (int end = 8192; end <= input.Length; end += 1024)
            {
                waveform.WriteEnvelope(start, end, output);
                Assert.Equal(input[start..end].Min(), output[0].Minimum);
                Assert.Equal(input[start..end].Max(), output[0].Maximum);
            }
    }
    [Fact]
    public void CameraBoundaryValidationIsConsistent()
    {
        var camera = new Camera1D(3, 2);
        foreach (double invalid in new[] { 0d, -1d, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.ScreenToWorld(1, invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.WorldToScreen(1, invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => camera.Apply(new ZoomCommand(1, invalid), 100));
        }
        var data = new UniformWaveform(new[] { 1d, 2d });
        Assert.Throws<ArgumentOutOfRangeException>(() => data.WriteEnvelope(2, 1, new EnvelopeBucket[1]));
    }
    [Fact]
    public void EveryBoundaryAlignmentMatchesScan()
    {
        var a = Enumerable.Range(0, 257).Select(i => i % 64 == 0 ? double.NaN : i == 63 ? 1000d : -i * 1d).ToArray();
        var w = new UniformWaveform(a);
        var bins = new EnvelopeBucket[1];
        for (int start = 0; start < a.Length; start++)
            for (int end = start + 1; end <= a.Length; end++)
            {
                w.WriteEnvelope(start, end, bins);
                var values = a[start..end];
                var known = values.Where(double.IsFinite).ToArray();
                Assert.Equal(values.Count(double.IsNaN), bins[0].UnknownCount);
                Assert.Equal(known.Length == 0 ? double.NaN : known.Min(), bins[0].Minimum);
                Assert.Equal(known.Length == 0 ? double.NaN : known.Max(), bins[0].Maximum);
            }
    }
    [Fact]
    public void CompactHierarchyStorageIsAccounted()
    {
        var w = new UniformWaveform(new double[1_000_000]);
        Assert.InRange(w.StorageBytes, 8_000_000, 9_000_000);
    }
    // Powers of two make scale arithmetic exact. Nearby world differences satisfy Sterbenz's lemma;
    // the final center addition incurs at most one world ULP. Screen rounding adds one screen ULP.
    [Fact]
    public void LargeEpochRoundTripsHaveExplicitUlpBounds() => Gen.Int[20, 50].Sample(exponent =>
    {
        var random = new Random(exponent);
        double center = Math.ScaleB(1.25, exponent);
        double ulp = Math.BitIncrement(center) - center;
        for (int i = 0; i < 100; i++)
        {
            double scale = Math.ScaleB(1, random.Next(-10, 11));
            var camera = new Camera1D(center, scale);
            double world = center + random.Next(-10000, 10001) * ulp;
            double pixel = camera.WorldToScreen(world, 1024);
            double reconstructed = camera.ScreenToWorld(pixel, 1024);
            Assert.InRange(Math.Abs(reconstructed - world), 0, ulp);
            double requested = random.NextDouble() * 1024;
            double projected = camera.WorldToScreen(camera.ScreenToWorld(requested, 1024), 1024);
            double pixelUlp = Math.BitIncrement(1024d) - 1024d;
            Assert.InRange(Math.Abs(projected - requested), 0, ulp * scale + pixelUlp);
        }
    }, seed: "5646120398765", iter: 100);
    [Fact]
    public void CameraRebasesAndZoomRetainsAnchor()
    {
        var c = new Camera1D(1e12, 8);
        Assert.Equal(520, c.WorldToScreen(1e12 + 2.5, 1000));
        var anchor = c.ScreenToWorld(120, 1000);
        var z = c.Apply(new ZoomCommand(120, 4), 1000);
        Assert.Equal(anchor, z.ScreenToWorld(120, 1000));
        Assert.Equal(1e12 - 10, c.Apply(new PanCommand(80)).Center);
    }
    [Fact]
    public void InvalidValuesReject()
    {
        foreach (var v in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Camera1D(v, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Camera1D(0, v));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new Camera1D(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Camera1D(0, 1).Apply(new ZoomCommand(0, -1), 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new UniformWaveform(new[] { double.PositiveInfinity }));
    }
    [Fact]
    public void EnvelopePreservesSpikeUnknownsAndOwnedSnapshot()
    {
        var a = new double[1_000_003];
        a[513] = 999;
        a[999_999] = -83;
        a[23] = double.NaN;
        var w = new UniformWaveform(a);
        a[513] = 0;
        var output = new EnvelopeBucket[521];
        Assert.Equal(521, w.WriteEnvelope(0, w.Count, output));
        Assert.Equal(999, output.Max(x => x.Maximum));
        Assert.Equal(-83, output.Min(x => x.Minimum));
        Assert.Equal(1, output.Sum(x => x.UnknownCount));
        Assert.Equal(0, output[0].Start);
        Assert.Equal(w.Count, output[^1].EndExclusive);
    }
    [Fact]
    public void HierarchyMatchesIndependentScan() => Gen.Int[1, 999].Sample(length =>
    {
        var random = new Random(length);
        var a = Enumerable.Range(0, length).Select(_ => random.Next(-100, 100) * 1d).ToArray();
        var w = new UniformWaveform(a);
        var bins = new EnvelopeBucket[Math.Min(length, 17)];
        w.WriteEnvelope(0, length, bins);
        foreach (var b in bins)
        {
            var expected = a[b.Start..b.EndExclusive];
            Assert.Equal(expected.Min(), b.Minimum);
            Assert.Equal(expected.Max(), b.Maximum);
        }
    }, seed: "5646120312345", iter: 1000);
    [Fact]
    public void SeededSubrangesMatchNaNAwareReference()
    {
        var random = new Random(0x5646);
        for (int trial = 0; trial < 500; trial++)
        {
            int n = random.Next(1, 1000);
            var a = Enumerable.Range(0, n).Select(_ => random.Next(5) == 0 ? double.NaN : random.Next(-99, 100) * 1d).ToArray();
            var w = new UniformWaveform(a);
            int start = random.Next(n), end = random.Next(start + 1, n + 1);
            var bins = new EnvelopeBucket[random.Next(1, 80)];
            int count = w.WriteEnvelope(start, end, bins);
            for (int i = 0; i < count; i++)
            {
                var b = bins[i];
                var known = a[b.Start..b.EndExclusive].Where(double.IsFinite).ToArray();
                Assert.Equal(a[b.Start..b.EndExclusive].Count(double.IsNaN), b.UnknownCount);
                if (known.Length == 0)
                    Assert.True(double.IsNaN(b.Minimum) && double.IsNaN(b.Maximum));
                else
                {
                    Assert.Equal(known.Min(), b.Minimum);
                    Assert.Equal(known.Max(), b.Maximum);
                }
                if (i > 0)
                    Assert.Equal(bins[i - 1].EndExclusive, b.Start);
            }
        }
    }
    [Fact]
    public void CameraRejectsOverflowAndMalformedCommands()
    {
        var c = new Camera1D(0, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => c.WorldToScreen(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => c.ScreenToWorld(double.NaN, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => c.Apply(new PanCommand(double.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Camera1D(0, double.MaxValue).Apply(new ZoomCommand(0, 2), 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Camera1D(0, double.MaxValue).WorldToScreen(2, 100));
        Assert.Equal(5, c.Apply(new CursorCommand(55), 100));
        Assert.Equal(0, new UniformWaveform([]).WriteEnvelope(0, 0, new EnvelopeBucket[1]));
    }
    [Fact]
    public void QueryIsAllocationFreeAndBoundsAreExplicit()
    {
        var w = new UniformWaveform(new[] { 1d, double.NaN, 3d });
        var b = new EnvelopeBucket[8];
        Assert.Equal(3, w.WriteEnvelope(0, 3, b));
        Assert.True(double.IsNaN(b[1].Minimum));
        Assert.Throws<ArgumentOutOfRangeException>(() => w.WriteEnvelope(-1, 3, b));
        Assert.Throws<ArgumentOutOfRangeException>(() => w.WriteEnvelope(0, 4, b));
        Assert.Equal(0, w.WriteEnvelope(1, 1, b));
        Assert.Equal(0, w.WriteEnvelope(0, 3, Span<EnvelopeBucket>.Empty));
        for (int i = 0; i < 100; i++)
            w.WriteEnvelope(0, 3, b);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
            w.WriteEnvelope(0, 3, b);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
