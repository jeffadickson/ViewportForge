using BenchmarkDotNet.Attributes;
using ViewportForge.Core;
using ViewportForge.Gallery;
using ViewportForge.Reference;
using ViewportForge.Rendering;
using ViewportForge.Skia;
using ViewportForge.WebGPU;
using System.Numerics;

/// <summary>Public-library CPU raster workloads, excluding initialization and explicit image export.</summary>
[MemoryDiagnoser]
public class FoundationCpuBenchmarks
{
    private Primitive[] data = null!;
    private IRenderBackend backend = null!;
    /// <summary>Concrete rasterizer baseline.</summary>
    [Params("reference", "skia")] public string Backend { get; set; } = "reference";
    /// <summary>Visible primitives, independent of the fixed 1280x720 framebuffer.</summary>
    [Params(256, 4096)] public int Count { get; set; }
    /// <summary>Creates persistent resources outside the measured operation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        data = GalleryRunner.CreateWorkload(1280, 720, Count);
        backend = Backend == "reference" ? new ReferenceBackend(1280, 720, Count) : new SkiaBackend(1280, 720, Count);
    }
    /// <summary>Measures validation, clear and completed CPU rasterization.</summary>
    [Benchmark] public RenderStatus Raster() => backend.TryRender(data, new Vector4(.02f, .03f, .04f, 1), out _);
    /// <summary>Releases all owned raster resources.</summary>
    [GlobalCleanup] public void Cleanup() => backend.Dispose();
}

/// <summary>Explicit physical-GPU benchmark; CPU encode/submit/queue completion, no display or readback.</summary>
[MemoryDiagnoser]
public class FoundationGpuBenchmarks
{
    private Primitive[] data = null!;
    private WebGpuBackend backend = null!;
    /// <summary>Visible primitive batch size.</summary>
    [Params(256, 4096)] public int Count { get; set; }
    /// <summary>Requires explicit hardware opt-in and allocates persistent GPU resources.</summary>
    [GlobalSetup]
    public void Setup()
    {
        if (Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS") != "1") throw new InvalidOperationException("Physical GPU benchmark requires explicit opt-in.");
        backend = new(1280, 720, Count, true); data = GalleryRunner.CreateWorkload(1280, 720, Count);
    }
    /// <summary>Waits for actual queue completion; this is not isolated GPU timestamp time.</summary>
    [Benchmark]
    public RenderStatus CompleteFrame()
    {
        var status = backend.TryRender(data, new Vector4(.02f, .03f, .04f, 1), out _);
        return status == RenderStatus.Success ? backend.WaitIdle(TimeSpan.FromSeconds(10)) : status;
    }
    /// <summary>Retires pending work and releases native creation references.</summary>
    [GlobalCleanup] public void Cleanup() => backend.Dispose();
}
