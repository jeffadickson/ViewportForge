using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using SkiaSharp;
using ViewportForge.Experiments;
if (args.FirstOrDefault() == "--real-text-smoke")
{
    var benchmark = new RealTextBenchmarks();
    try { benchmark.Setup(); benchmark.SkiaCpu(); benchmark.WebGpuCompleted(); }
    finally { benchmark.Cleanup(); }
    Console.WriteLine("Prepared real text CPU/GPU completion smoke passed; no timing qualification.");
    return;
}
if (args.FirstOrDefault() == "--analog-viewport-probe")
{
    AnalogViewportProbe.Run(args);
    return;
}
if (args.FirstOrDefault() == "--gpu-text-probe")
{
    GpuTextTimingProbe.Run();
    return;
}
if (args.FirstOrDefault() == "--interaction-probe")
{
    foreach (var count in new[] { 120, 4096 })
    {
        var benchmark = new ViewportInteractionBenchmarks { Count = count }; benchmark.Setup();
        for (var i = 0; i < 100; i++) benchmark.PanAndPrepare();
        var times = new FrameMeasurements(1000);
        for (var i = 0; i < 1000; i++)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread(); var start = System.Diagnostics.Stopwatch.GetTimestamp();
            benchmark.PanAndPrepare();
            times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated);
        }
        var result = times.Summarize();
        Console.WriteLine(FormattableString.Invariant($"CPU command+geometry count={count}; measured={result.Captured}; warmups=100; p50={result.P50:F4}ms; p95={result.P95:F4}ms; p99={result.P99:F4}ms; worst={result.WorstCaptured:F4}ms; managed-current-thread={result.BytesPerCapturedFrame:F2}B/op; rendering/presentation=excluded"));
    }
    return;
}
if (args.FirstOrDefault() == "--query-probe")
{
    var count = args.Length > 1 ? int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 1_000_000;
    ArgumentOutOfRangeException.ThrowIfLessThan(count, 4096); ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 10_000_000);
    var benchmark = new EngineeringBenchmarks { Samples = count };
    var setup = System.Diagnostics.Stopwatch.StartNew(); benchmark.Setup(); setup.Stop();
    for (var i = 0; i < 30; i++) benchmark.Hierarchy();
    var times = new FrameMeasurements(240);
    for (var i = 0; i < 240; i++)
    {
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var start = System.Diagnostics.Stopwatch.GetTimestamp();
        benchmark.Hierarchy();
        times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated);
    }
    var result = times.Summarize();
    Console.WriteLine(FormattableString.Invariant($"exact-envelope-query samples={count}; bins=4096; setup-and-oracle={setup.Elapsed.TotalMilliseconds:F3}ms; measured={result.Captured}; warmups=30; p50={result.P50:F4}ms; p95={result.P95:F4}ms; p99={result.P99:F4}ms; worst={result.WorstCaptured:F4}ms; managed-current-thread={result.BytesPerCapturedFrame:F2}B/query; GPU=none"));
    return;
}
BenchmarkSwitcher.FromAssembly(typeof(SkiaBenchmarks).Assembly).Run(args);
/// <summary>CPU raster baseline only; this benchmark never claims GPU qualification.</summary>
[MemoryDiagnoser]
public class SkiaBenchmarks
{
    private SKSurface surface = null!;
    private SKPaint paint = null!;
    [Params(1280, 3840)] public int Width { get; set; }
    [GlobalSetup]
    public void Setup()
    {
        surface = SKSurface.Create(new SKImageInfo(Width, Width * 9 / 16, SKColorType.Bgra8888, SKAlphaType.Premul));
        paint = new SKPaint { Color = new SKColor(26, 230, 153), IsAntialias = false };
    }
    [Benchmark] public void Raster16384() => SkiaWorkload.Draw(surface.Canvas, paint, Width, Width * 9 / 16, 16384);
    [GlobalCleanup] public void Cleanup() { paint.Dispose(); surface.Dispose(); }
}
