using ViewportForge.Experiments;
using Xunit;
namespace ViewportForge.Tests;

/// <summary>Native backend tests are opt-in; software acceptance requires a separate explicit flag.</summary>
public sealed class NativeGpuFactAttribute : FactAttribute
{
    public NativeGpuFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS") != "1")
            Skip = "Native GPU tests require VIEWPORTFORGE_NATIVE_GPU_TESTS=1";
    }
}
[CollectionDefinition("NativeGpu", DisableParallelization = true)]
public sealed class NativeGpuCollection { }
[Collection("NativeGpu")]
[Trait("Category", "NativeGpu")]
public sealed class NativeGpuTests
{
    [NativeGpuFact]
    public void DisjointLayersMatchContiguousOracleAndRejectInvalidRangesAtomically()
    {
        using var probe = new RawGpuProbe(1024, 512, 129, RequireHardware, uploaded: true);
        var geometry = SkiaWorkload.PrepareInstances();
        probe.UpdateInstanceRange(8192, geometry.AsSpan(1, 128));
        probe.SetInstanceLayers(1, 8192, 128);
        Assert.Throws<ArgumentOutOfRangeException>(() => probe.UpdateInstanceRange(-1, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => probe.UpdateInstanceRange(16384, geometry.AsSpan(0, 1)));
        Assert.Throws<ArgumentException>(() => probe.UpdateInstanceRange(0, [new(0, 0, 1, 1), new(float.NaN, 0, 1, 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => probe.SetInstanceLayers(8193, 8192, 1));
        probe.UpdateInstanceRange(16384, []);
        Assert.Equal(128ul * 16, probe.UpdateUploadBytes);
        probe.Render();
        // VerifyRaster's existing oracle expects the first count instances, so restore only
        // metadata after rendering. The pixels must still contain the two disjoint batches.
        probe.SetCount(129); probe.VerifyRaster();
        probe.SetInstanceLayers(0, 8192, 0); probe.Resize(0, 0); Assert.False(probe.Render());
        probe.Resize(1024, 512); probe.Render();
        probe.Dispose();
        Assert.Throws<ObjectDisposedException>(() => probe.UpdateInstances([]));
        Assert.Throws<ObjectDisposedException>(() => probe.UpdateInstanceRange(0, []));
        Assert.Throws<ObjectDisposedException>(() => probe.SetInstanceLayers(0, 0, 0));
    }
    [NativeGpuFact]
    public void DynamicGeometryRejectsMalformedUpdatesBeforePublishing()
    {
        using var probe = new RawGpuProbe(1024, 512, 129, RequireHardware, uploaded: true);
        Assert.Throws<ArgumentOutOfRangeException>(() => probe.UpdateInstances([]));
        Assert.Throws<ArgumentException>(() => probe.UpdateInstances([new(float.NaN, 0, 1, 1)]));
        Assert.Throws<ArgumentException>(() => probe.UpdateInstances([new(0, 0, -1, 1)]));
        Assert.Equal(0ul, probe.UpdateUploadBytes);
        probe.Render(); probe.VerifyRaster();
        var geometry = SkiaWorkload.PrepareInstances();
        probe.UpdateInstances(geometry.AsSpan(0, 1));
        Assert.Equal(16ul, probe.UpdateUploadBytes);
        probe.Render(); probe.VerifyRaster();
    }
    private static bool RequireHardware => Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU") != "1";
    [NativeGpuFact]
    public void UploadedIrregularGeometryPersistsAcrossCountsFramesAndResize()
    {
        var probe = new RawGpuProbe(1024, 512, 1, RequireHardware, uploaded: true);
        using (probe)
        {
            Assert.Equal(262144UL, probe.UploadBytes);
            foreach (var count in new[] { 1, 129, 16384 })
            {
                probe.SetCount(count); probe.Render(); probe.VerifyRaster();
                Assert.Equal(262144UL, probe.UploadBytes);
            }
            probe.Resize(0, 0); Assert.False(probe.Render());
            probe.Resize(1024, 512); probe.SetCount(8193); probe.Render(); probe.VerifyRaster();
            Assert.Equal(262144UL, probe.UploadBytes);
        }
        Assert.Equal(probe.Acquired, probe.Released);
        Assert.Equal(0, RawGpuProbe.LiveReferences); Assert.Equal(0, NativeCompletion.LiveStates);
    }
    [NativeGpuFact]
    public void ResizeSuspendInvalidInputAndResumePreservePixelsAndOwnership()
    {
        var probe = new RawGpuProbe(1024, 512, 129, RequireHardware);
        using (probe)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => probe.Resize(-1, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => probe.SetCount(0));
            probe.Resize(0, 0); probe.Render();
            probe.Resize(1920, 1080); probe.SetCount(1); probe.Render();
            probe.Resize(1024, 512); probe.Render(); probe.VerifyRaster();
            probe.SetCount(16384); probe.Render(); probe.VerifyRaster();
        }
        Assert.Equal(probe.Acquired, probe.Released);
        Assert.Equal(0, RawGpuProbe.LiveReferences); Assert.Equal(0, NativeCompletion.LiveStates);
        Assert.Throws<ObjectDisposedException>(() => probe.Resize(1, 1));
        Assert.Throws<ObjectDisposedException>(() => probe.SetCount(1));
    }
    [NativeGpuFact]
    public void IndependentPixelsCoverFirstPartialAndFinalRows()
    {
        foreach (var count in new[] { 1, 129, 16384 })
        {
            var probe = new RawGpuProbe(1024, 512, count, RequireHardware);
            using (probe) { probe.Render(); probe.VerifyRaster(); }
            Assert.Equal(probe.Acquired, probe.Released);
            Assert.Equal(0, RawGpuProbe.LiveReferences); Assert.Equal(0, NativeCompletion.LiveStates);
        }
    }
    [NativeGpuFact]
    public void AbandonedNonNullResultsAndPendingShutdownReleaseReferences()
    {
        var before = NativeCompletion.ReleasedUnconsumedHandles;
        using (var probe = new RawGpuProbe(1024, 512, 129, RequireHardware)) { probe.VerifyAbandonedResults(); }
        Assert.Equal(before + 4, NativeCompletion.ReleasedUnconsumedHandles);
        var pending = new RawGpuProbe(1024, 512, 129, RequireHardware);
        pending.Render(); pending.VerifyPendingShutdown(); pending.Dispose();
        Assert.Equal(pending.Acquired, pending.Released);
        Assert.Equal(0, RawGpuProbe.LiveReferences); Assert.Equal(0, NativeCompletion.LiveStates);
    }
    [NativeGpuFact]
    public void PartialConstructionFailureAndRepeatedLifecyclesRemainUsable()
    {
        Assert.Throws<RawGpuValidationException>(() => new RawGpuProbe(1024, 512, 129, RequireHardware, shaderSource: "invalid WGSL"));
        Assert.Equal(0, RawGpuProbe.LiveReferences); Assert.Equal(0, NativeCompletion.LiveStates);
        for (var cycle = 0; cycle < 16; cycle++)
        {
            var probe = new RawGpuProbe(1024, 512, 129, RequireHardware);
            using (probe) { for (var frame = 0; frame < 8; frame++) probe.Render(); }
            probe.Dispose(); Assert.Throws<ObjectDisposedException>(() => probe.Render());
            Assert.Equal(probe.Acquired, probe.Released);
            Assert.Equal(0, RawGpuProbe.LiveReferences); Assert.Equal(0, NativeCompletion.LiveStates);
        }
    }
}
