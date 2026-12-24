using BenchmarkDotNet.Attributes;
using ViewportForge.Core;
using ViewportForge.Interaction;

/// <summary>CPU command plus double culling and complete geometry preparation; excludes rendering and presentation.</summary>
[MemoryDiagnoser]
public class ViewportInteractionBenchmarks
{
    private ViewportController controller = null!;
    private Primitive[] destination = null!;
    private bool forward;
    /// <summary>Bounded scene size; every rectangle is visible in the initial frame.</summary>
    [Params(120, 4096)] public int Count { get; set; }
    /// <summary>Creates the immutable large-origin scene outside measurement.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var scene = new WorldRectangle[Count];
        for (var i = 0; i < Count; i++) scene[i] = new(i, 1e12 + i % 64 * 10, 1e12 + i / 64 * 10, 8, 8);
        controller = new(scene, new(new(1e12 - 20, 1e12 - 20), 1));
        destination = new Primitive[8192];
    }
    /// <summary>Alternates pan direction so measured scene visibility stays stable.</summary>
    [Benchmark]
    public int PanAndPrepare()
    {
        forward = !forward;
        controller.Execute(new(ViewportAction.Pan, new(forward ? 1 : -1, 0)));
        if (!controller.TryWritePrimitives(destination, out var count)) throw new InvalidOperationException("Geometry capacity exceeded");
        return count;
    }
}
