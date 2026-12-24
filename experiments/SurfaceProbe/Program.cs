using ViewportForge.Experiments;
using SkiaSharp;
using System.Diagnostics;
using Avalonia;

if (args.Length == 0) { Console.WriteLine("Modes: raw-gpu | raw-reference | raw-check | raw-lifecycle | skia | gpu | gpu-check (physical only) | gpu-reference (any adapter) | native | avalonia-skia | avalonia-gpu. Optional: width height count frames (offscreen) or duration-seconds (native), followed by --smoke and/or --uploaded. Defaults: 1280 720 16384 120; raw-lifecycle defaults to 8 cycles (maximum 64). Native presentation supports Windows HWND and Linux x64 X11 (including XWayland). --uploaded applies to raw, native, Avalonia and Skia paths, not the historical managed gpu modes."); return 0; }
try
{
    var mode = args[0];
    var uploaded = args.Contains("--uploaded");
    if (!new[] { "waveform-skia", "waveform-gpu", "skia", "gpu", "gpu-check", "gpu-reference", "raw-gpu", "raw-reference", "raw-check", "raw-lifecycle", "native", "avalonia-skia", "avalonia-gpu" }.Contains(mode)) throw new ArgumentException("Unknown mode");
    int Read(int i, int fallback) => args.Length > i ? int.Parse(args[i], System.Globalization.CultureInfo.InvariantCulture) : fallback;
    if (mode is "waveform-skia" or "waveform-gpu")
    {
        var width = Read(1, 1280); var height = Read(2, 720); var samples = Read(3, 1_000_000);
        Workload.Validate(width, height, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(samples, 1000); ArgumentOutOfRangeException.ThrowIfGreaterThan(samples, 10_000_000);
        return WaveformDemo.Start(mode == "waveform-gpu", width, height, samples, args.Contains("--smoke"));
    }
    var w = Read(1, 1280); var h = Read(2, 720); var n = Read(3, 16384); var frames = Read(4, mode == "raw-lifecycle" ? 8 : 120);
    Workload.Validate(w, h, n); ArgumentOutOfRangeException.ThrowIfLessThan(frames, 1); ArgumentOutOfRangeException.ThrowIfGreaterThan(frames, 100000);
    if (mode.StartsWith("avalonia", StringComparison.Ordinal))
    {
        ProbeApp.Gpu = mode == "avalonia-gpu"; ProbeApp.Count = n; ProbeApp.Smoke = args.Contains("--smoke"); ProbeApp.RequestedWidth = w; ProbeApp.RequestedHeight = h;
        ProbeApp.Uploaded = uploaded;
        return AppBuilder.Configure<ProbeApp>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
    }
    if (mode is "gpu-check" or "gpu-reference") { using var check = new GpuProbe(1024, 512, 129, requireHardware: mode == "gpu-check"); check.Render(true); check.VerifyPartialRaster(); return 0; }
    if (mode is "raw-reference" or "raw-check")
    {
        foreach (var instances in new[] { 1, 129, 16384 })
        {
            var raw = new RawGpuProbe(1024, 512, instances, requireHardware: mode == "raw-check", uploaded: uploaded);
            using (raw) { raw.Render(); raw.VerifyRaster(); }
            if (raw.Acquired != raw.Released || RawGpuProbe.LiveReferences != 0 || NativeCompletion.LiveStates != 0) throw new InvalidOperationException("Unbalanced raw ownership");
            Console.WriteLine($"Raw references acquired={raw.Acquired}, released={raw.Released}; live={RawGpuProbe.LiveReferences}; callback states={NativeCompletion.LiveStates}");
        }
        return 0;
    }
    if (mode == "raw-gpu")
    {
        var raw = new RawGpuProbe(w, h, n, uploaded: uploaded);
        Console.WriteLine($"Workload={(uploaded ? "persistent-irregular" : "procedural-grid")}; initialization-upload={raw.UploadBytes}B; steady-upload=0B/frame");
        using (raw) Measure("Raw WebGPU encode+submit+completion (not GPU timestamp or display)", () => raw.Render(), frames);
        if (raw.Acquired != raw.Released || RawGpuProbe.LiveReferences != 0 || NativeCompletion.LiveStates != 0) throw new InvalidOperationException("Unbalanced raw ownership");
        Console.WriteLine($"Raw references acquired={raw.Acquired}, released={raw.Released}; live=0; callback states=0");
        return 0;
    }
    if (mode == "raw-lifecycle")
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frames, 64);
        for (var cycle = 0; cycle < frames; cycle++)
        {
            var raw = new RawGpuProbe(1024, 512, 129);
            using (raw) { for (var frame = 0; frame < 8; frame++) raw.Render(); raw.VerifyRaster(); }
            raw.Dispose();
            if (raw.Acquired != raw.Released || RawGpuProbe.LiveReferences != 0 || NativeCompletion.LiveStates != 0) throw new InvalidOperationException("Raw lifecycle imbalance");
            try { raw.Render(); throw new InvalidOperationException("Disposed render was accepted"); } catch (ObjectDisposedException) { }
        }
        using (var abandoned = new RawGpuProbe(1024, 512, 129)) { abandoned.VerifyAbandonedResults(); }
        var pendingShutdown = new RawGpuProbe(1024, 512, 129); pendingShutdown.Render(); pendingShutdown.VerifyPendingShutdown();
        if (RawGpuProbe.LiveReferences != 0 || NativeCompletion.LiveStates != 0) throw new InvalidOperationException("Pending shutdown imbalance");
        // A real malformed shader challenges partial native construction and cleanup.
        var rejected = false;
        try { using var invalid = new RawGpuProbe(1024, 512, 129, shaderSource: "invalid WGSL"); }
        catch (RawGpuValidationException) { rejected = true; }
        if (!rejected || RawGpuProbe.LiveReferences != 0 || NativeCompletion.LiveStates != 0) throw new InvalidOperationException("Malformed shader cleanup failed");
        Console.WriteLine($"Raw lifecycle passed: cycles={frames}; double disposal; disposed-render rejection; malformed shader rejected; live references=0; callback states=0");
        return 0;
    }
    if (mode == "native")
    {
        if (OperatingSystem.IsLinux()) return RunX11(w, h, n, frames, uploaded, args.Contains("--smoke"));
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Native presentation currently supports Windows HWND only");
        NativeWindow.SetProcessDpiAwarenessContext(-4);
        var hwnd = NativeWindow.Create(0, w, h);
        try
        {
            using var renderer = new RawGpuProbe(w, h, n, hwnd: hwnd, uploaded: uploaded);
            var interaction = new ProbeInteraction(n);
            using var input = NativeWindow.AttachWheel(hwnd, direction => renderer.SetCount(interaction.Execute(new AdjustVisibleCount(direction))));
            var clock = Stopwatch.StartNew();
            var measurements = new FrameMeasurements(); var resized = false; var injected = false; var submissions = 0;
            while (NativeWindow.IsWindow(hwnd) && NativeWindow.Pump() && clock.Elapsed.TotalSeconds < frames)
            {
                input.ThrowIfFaulted();
                if (args.Contains("--smoke"))
                {
                    if (!resized && clock.Elapsed.TotalSeconds > .5) { if (!NativeWindow.SetWindowPos(hwnd, 0, 0, 0, w < 1500 ? 1600 : 1000, 900, 6)) throw new InvalidOperationException("Native resize failed"); resized = true; }
                    if (!injected && clock.Elapsed.TotalSeconds > 1) { NativeWindow.SendMessage(hwnd, 0x020A, unchecked((nuint)(uint)(-120 << 16)), 0); injected = true; }
                }
                NativeWindow.GetClientRect(hwnd, out var r);
                if (r.Right > 0 && r.Bottom > 0)
                {
                    if (w != r.Right || h != r.Bottom) { w = r.Right; h = r.Bottom; renderer.Resize(w, h); }
                    var before = GC.GetAllocatedBytesForCurrentThread(); var start = Stopwatch.GetTimestamp();
                    if (renderer.Render(false)) { measurements.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before); submissions++; }
                }
                else Thread.Sleep(16);
            }
            measurements.Write("standalone-WebGPU-encode-submit-present-return");
            if (args.Contains("--smoke") && (submissions < 2 || !resized || !injected || interaction.Commands != 1 || interaction.Count != Math.Max(1, n - 128))) throw new InvalidOperationException("Native smoke failed");
            Console.WriteLine($"Native surface: submissions={submissions}; size={w}x{h}; dpi={NativeWindow.GetDpiForWindow(hwnd)}; commands={interaction.Commands}; smoke={args.Contains("--smoke")}");
        }
        finally { if (NativeWindow.IsWindow(hwnd)) NativeWindow.DestroyWindow(hwnd); }
        if (RawGpuProbe.LiveReferences != 0 || NativeCompletion.LiveStates != 0) throw new InvalidOperationException("Native cleanup imbalance");
        return 0;
    }
    if (mode == "gpu")
    {
        using var gpu = new GpuProbe(w, h, n);
        Measure("WebGPU offscreen encode+submit+completion (not GPU timestamp or display)", () => gpu.Render(true), frames);
    }
    else
    {
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)) ?? throw new InvalidOperationException("No Skia surface");
        using var paint = new SKPaint { Color = new SKColor(26, 230, 153), IsAntialias = false };
        var instances = uploaded ? SkiaWorkload.PrepareInstances() : [];
        Measure("Skia CPU raster completion", () => SkiaWorkload.Draw(surface.Canvas, paint, w, h, n, instances), frames);
    }
    return 0;
}
catch (Exception e) { Console.Error.WriteLine(e); return 1; }

static void Measure(string label, Action frame, int frames)
{
    for (var i = 0; i < 20; i++) frame();
    var samples = new double[frames]; var startAlloc = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < frames; i++) { var t = Stopwatch.GetTimestamp(); frame(); samples[i] = Stopwatch.GetElapsedTime(t).TotalMilliseconds; }
    var allocated = GC.GetAllocatedBytesForCurrentThread() - startAlloc; Array.Sort(samples);
    double P(double p) => samples[(int)Math.Ceiling(p * (samples.Length - 1))];
    Console.WriteLine($"{label}; frames={frames}; p50={P(.5):F4}ms; p95={P(.95):F4}ms; p99={P(.99):F4}ms; worst={samples[^1]:F4}ms; managed-current-thread={allocated / (double)frames:F2}B/frame");
}

static int RunX11(int width, int height, int count, int seconds, bool uploaded, bool smoke)
{
    using var window = new X11Window(width, height);
    var raw = new RawGpuProbe(width, height, count, hwnd: window.Handle, uploaded: uploaded, xDisplay: window.Display);
    using (raw)
    {
        var interaction = new ProbeInteraction(count);
        window.Wheel = direction => raw.SetCount(interaction.Execute(new(direction)));
        var timer = Stopwatch.StartNew(); var measurements = new FrameMeasurements();
        var resizeRequested = false; var resizeObserved = false; var injected = false; var submissions = 0;
        while (window.Pump() && timer.Elapsed.TotalSeconds < seconds)
        {
            if (smoke && !resizeRequested && timer.Elapsed.TotalSeconds > .5) { window.Resize(width < 1500 ? 1600 : 1000, 900); resizeRequested = true; }
            if (smoke && !injected && timer.Elapsed.TotalSeconds > 1) { window.InjectWheel(-1); injected = true; }
            window.GetSize(out var w, out var h);
            if (w != width || h != height) { raw.Resize(w, h); width = w; height = h; resizeObserved = true; }
            var before = GC.GetAllocatedBytesForCurrentThread(); var start = Stopwatch.GetTimestamp();
            if (raw.Render(false)) { measurements.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before); submissions++; }
        }
        measurements.Write("X11-WebGPU-encode-submit-present-return");
        if (smoke && (submissions < 2 || !resizeObserved || !injected || interaction.Commands != 1 || interaction.Count != Math.Max(1, count - 128))) throw new InvalidOperationException("X11 smoke failed");
        Console.WriteLine($"X11 surface: submissions={submissions}; size={width}x{height}; commands={interaction.Commands}; smoke={smoke}; native-Wayland=false");
    }
    if (raw.Acquired != raw.Released || RawGpuProbe.LiveReferences != 0 || NativeCompletion.LiveStates != 0) throw new InvalidOperationException("X11 native cleanup imbalance");
    return 0;
}
