using System.Numerics;
using ViewportForge.Avalonia;
using ViewportForge.Interaction;
using ViewportForge.Rendering;
using ViewportForge.WebGPU;
using Xunit;
namespace ViewportForge.InteractionTests;

/// <summary>Exercises the public publication entry point at the admitted selection capacity.</summary>
public sealed class FullSelectionFrameTests
{
    private static ViewportController SelectedScene()
    {
        var scene = Enumerable.Range(0, 4096).Select(i => new WorldRectangle(int.MaxValue - i, 10, 10, 10, 10)).ToArray();
        var controller = new ViewportController(scene, new(default, 1));
        Assert.Equal(ViewportOutcome.Success, controller.Execute(new(ViewportAction.BoxSelect, default, End: new(30, 30))));
        Assert.Equal(4096, controller.SelectedCount);
        return controller;
    }
    [Fact]
    public void AllSelectedEdgesPublishThroughTheActualPool()
    {
        var controller = SelectedScene(); using var pool = new ViewportFramePool();
        Assert.True(pool.TryPrepare(controller)); using var frame = pool.Retain()!;
        Assert.InRange(frame.Primitives.Length, 20480, 21000);
        Assert.Equal(1, pool.OutstandingBuffers);
        foreach (var primitive in frame.Primitives) Assert.True(primitive.IsValid);
    }
    [FullSceneGpuFact, Trait("Category", "NativeGpu")]
    public void PublishedMaximumSelectionCompletesOnTheRealBackend()
    {
        var controller = SelectedScene(); using var pool = new ViewportFramePool();
        Assert.True(pool.TryPrepare(controller)); using var frame = pool.Retain()!;
        using var backend = new WebGpuBackend(controller.Width, controller.Height, 32768,
            Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU") != "1");
        Assert.Equal(RenderStatus.Success, backend.TryRender(frame.Primitives, Vector4.Zero, out _));
        Assert.Equal(RenderStatus.Success, backend.WaitIdle(TimeSpan.FromSeconds(10)));
        Assert.Equal(1UL, backend.Statistics.Completed);
    }
}
/// <summary>Physical GPU opt-in; software qualification requires an additional explicit override.</summary>
public sealed class FullSceneGpuFactAttribute : FactAttribute
{
    /// <summary>Separates native GPU execution from ordinary headless CI.</summary>
    public FullSceneGpuFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS") != "1") Skip = "Requires native GPU opt-in.";
    }
}
