using System.Buffers;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ViewportForge.Automation;
using ViewportForge.Avalonia;
using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Rendering;
using ViewportForge.Text;
using ViewportForge.Waveforms;

try { ViewerApplication.Options = ViewerOptions.Parse(args); }
catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}
int exit = AppBuilder.Configure<ViewerApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
return exit != 0 ? exit : Volatile.Read(ref ViewerApplication.Failed) != 0 ? 1 : Environment.ExitCode;

internal sealed record ViewerOptions(bool Gpu, bool Smoke, bool Mcp, bool Stream, long Samples, string? Mapped, double SampleInterval, double TimeOrigin)
{
    internal static ViewerOptions Parse(string[] arguments)
    {
        bool gpu = false, smoke = false, mcp = false, stream = false;
        long samples = 1_000_000; string? mapped = null; double interval = 1e-9, origin = 1e12;
        for (int i = 0; i < arguments.Length; i++)
            switch (arguments[i])
            {
                case "--gpu": gpu = true; break;
                case "--smoke": smoke = true; break;
                case "--mcp": mcp = true; break;
                case "--stream": stream = true; break;
                case "--interval" when ++i < arguments.Length:
                    if (!double.TryParse(arguments[i], NumberStyles.Float, CultureInfo.InvariantCulture, out interval) || !double.IsFinite(interval) || interval <= 0)
                        throw new ArgumentException("--interval requires a finite positive sample spacing in seconds.");
                    break;
                case "--origin" when ++i < arguments.Length:
                    if (!double.TryParse(arguments[i], NumberStyles.Float, CultureInfo.InvariantCulture, out origin) || !double.IsFinite(origin))
                        throw new ArgumentException("--origin requires a finite engineering time origin in seconds.");
                    break;
                case "--samples" when ++i < arguments.Length:
                    if (!long.TryParse(arguments[i], NumberStyles.None, CultureInfo.InvariantCulture, out samples) || samples is < 1 or > 1_000_000_000)
                        throw new ArgumentException("--samples requires an integer from 1 through 1000000000.");
                    break;
                case "--mapped" when ++i < arguments.Length:
                    mapped = Path.GetFullPath(arguments[i]);
                    if (!File.Exists(mapped)) throw new FileNotFoundException("Mapped sample file is missing.", mapped);
                    long bytes = new FileInfo(mapped).Length;
                    if (bytes % sizeof(double) != 0 || bytes / sizeof(double) is < 1 or > 1_000_000_000)
                        throw new ArgumentException("Mapped input must contain 1 through 1000000000 little-endian float64 values.");
                    samples = bytes / sizeof(double); break;
                default: throw new ArgumentException("Unknown or incomplete option. Use --gpu, --smoke, --mcp, --samples N, --mapped FILE, --stream, --interval SECONDS, or --origin SECONDS.");
            }
        if (smoke && mcp) throw new ArgumentException("--smoke and --mcp cannot share stdout.");
        if (mapped is not null && stream) throw new ArgumentException("Choose --mapped or --stream.");
        if (mapped is not null) samples = new FileInfo(mapped).Length / sizeof(double);
        if (gpu && !OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("--gpu requires the Windows native child host; use Skia on other platforms.");
        if (!double.IsFinite((samples - 1) * interval)) throw new ArgumentException("The configured sample offsets must remain finite.");
        return new(gpu, smoke, mcp, stream, samples, mapped, interval, origin);
    }
}

/// <summary>Native analog sample using the shared typed command adapters and immutable data snapshots.</summary>
public sealed class ViewerApplication : Application
{
    internal static int Failed;
    internal static ViewerOptions Options { get; set; } = new(false, false, false, false, 1_000_000, null, 1e-9, 1e12);
    /// <inheritdoc/>
    public override void Initialize()
    {
        Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
    }
    /// <inheritdoc/>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var session = new ViewerSession(Options);
            desktop.MainWindow = session.Window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}

// All model/controller/source replacement is UI-owned. Workers create immutable data only;
// compositor draw operations retain prepared geometry/text, never the current source.
internal sealed class ViewerSession
{
    private readonly ViewerOptions options;
    private readonly CancellationTokenSource stop = new();
    private readonly AvaloniaGlyphCache glyphs = new();
    private readonly WaveformController controller;
    private readonly EngineeringViewport? skia;
    private readonly WebGpuViewportHost? gpu;
    private readonly Control viewport;
    private readonly TextBlock status = new() { Margin = new Thickness(12, 6), TextWrapping = TextWrapping.Wrap };
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource dataFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IAnalogSource ownedSource;
    private Task acquisition = Task.CompletedTask, automation = Task.CompletedTask, smoke = Task.CompletedTask;
    private bool closed, dataLoaded;
    private long publicationPrepared, publicationRendered;
    private ulong publicationSubmitted, publicationRevision;
    private ulong labelsRevision = ulong.MaxValue;
    private ulong statusRevision = ulong.MaxValue;
    private long statusCount = -1;
    internal Window Window { get; }

    internal ViewerSession(ViewerOptions options)
    {
        this.options = options;
        ownedSource = new UniformAnalogSource([], options.SampleInterval, options.TimeOrigin);
        controller = new WaveformController(new AnalogEnvelopeIndex(ownedSource));
        skia = options.Gpu ? null : new EngineeringViewport(controller);
        gpu = options.Gpu ? new WebGpuViewportHost(controller) : null;
        viewport = (Control?)gpu ?? skia!;
        var help = new TextBlock { Margin = new Thickness(12, 6), TextWrapping = TextWrapping.Wrap,
            Text = "Middle/right drag: pan • wheel: time zoom • click: inspect • Alt: snap • Shift drag: select time • Ctrl+Shift drag: time/voltage box zoom • R: fit/follow • Ctrl+Z/Y: undo/redo" };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(12, 4) };
        foreach (var action in new[] { ViewportAction.Reset, ViewportAction.Undo, ViewportAction.Redo, ViewportAction.ClearCursor })
        {
            var button = new Button { Content = action == ViewportAction.Reset ? "Fit / follow" : action.ToString() };
            button.Click += (_, _) => { Execute(new(action, default)); UpdateState(null, EventArgs.Empty); };
            buttons.Children.Add(button);
        }
        var panel = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(10, 16, 24)) };
        foreach (Control control in new Control[] { help, buttons, status }) { DockPanel.SetDock(control, Dock.Top); panel.Children.Add(control); }
        panel.Children.Add(viewport);
        Window = new Window { Title = "ViewportForge analog waveform", Width = 1120, Height = 680, Content = panel };
        if (gpu is not null) gpu.StateChanged += UpdateState; else skia!.StateChanged += UpdateState;
        Window.Opened += (_, _) =>
        {
            UpdateState(null, EventArgs.Empty);
            acquisition = AcquireAsync();
            if (options.Mcp) automation = RunMcpAsync();
            if (options.Smoke) smoke = RunSmokeAsync();
        };
        Window.Closed += (_, _) =>
        {
            closed = true; stop.Cancel();
            if (gpu is not null) gpu.StateChanged -= UpdateState; else skia!.StateChanged -= UpdateState;
            gpu?.Dispose(); skia?.Dispose(); glyphs.Dispose(); ownedSource.Dispose();
            // Do not block the owner while outstanding worker dispatches observe cancellation.
            _ = Task.WhenAll(acquisition, automation, smoke).ContinueWith(t =>
            { _ = t.Exception; stop.Dispose(); }, TaskScheduler.Default);
        };
    }

    private ViewportOutcome Execute(ViewportCommand command) => gpu?.Execute(command) ?? skia!.Execute(command);
    private void Refresh()
    {
        if (gpu is not null) gpu.Execute(new(ViewportAction.Resize, new(controller.Width, controller.Height)));
        else skia!.Refresh();
    }
    private void UpdateState(object? sender, EventArgs args)
    {
        if (closed) return;
        if (labelsRevision != controller.Revision && controller.Width > 1 && controller.Height > 1)
        {
            int w = controller.Width, h = controller.Height;
            string cursor = controller.InspectCursor() is { } sample
                ? FormattableString.Invariant($"Sample {sample.Index}; offset {sample.Offset:G17} s; V = ") + (double.IsNaN(sample.Value) ? "unknown" : sample.Value.ToString("G17", CultureInfo.InvariantCulture))
                : controller.CursorVisible ? "Cursor outside viewport / no samples" : "Cursor: move to inspect; orange marks unknown data";
            TextLabel[] labels = [
                new(FormattableString.Invariant($"Time origin {ownedSource.TimeOrigin:G17} s; offsets remain separate"), 8, 5),
                new(FormattableString.Invariant($"t offset {controller.TimeStart:G17} s; span {controller.TimeSpan:G17} s"), 8, 30),
                new(FormattableString.Invariant($"V center {controller.VoltageCenter:G17}; span {controller.VoltageSpan:G17}"), 8, 55),
                new(cursor, 8, Math.Max(80, h - 32))];
            var result = glyphs.TryPrepareLabels(labels, 17, out var frame);
            if (result != TextStatus.Success || frame is null) throw new InvalidOperationException($"Axis text preparation: {result}");
            using (frame) { if (gpu is not null) gpu.SetTextFrame(frame); else skia!.SetTextFrame(frame); }
            labelsRevision = controller.Revision;
        }
        double physicalWidth = viewport.Bounds.Width * Window.RenderScaling, physicalHeight = viewport.Bounds.Height * Window.RenderScaling;
        if (gpu is { LastStatus: RenderStatus.DeviceLost or RenderStatus.InvalidInput })
            ready.TrySetException(new InvalidOperationException(gpu.LastFailure ?? "GPU frame rejected."));
        bool loadedFrame = controller.PreparedFrames > publicationPrepared &&
            (gpu?.Backend is { } loadedGpu
                ? loadedGpu.Statistics.Submitted > publicationSubmitted && loadedGpu.Statistics.Completed >= loadedGpu.Statistics.Submitted
                : skia!.RenderedFrames > publicationRendered && skia.RenderedRevision is { } drawnRevision && drawnRevision >= publicationRevision);
        if (dataLoaded && loadedFrame && physicalWidth > 1 && physicalHeight > 1 && Math.Abs(controller.Width - physicalWidth) <= 1
            && Math.Abs(controller.Height - physicalHeight) <= 1) ready.TrySetResult();
        // A Skia completion notification must not continuously invalidate text with a changing
        // draw counter. GPU's native presentation progress is already quarter-second coalesced.
        if (gpu is not null || statusRevision != controller.Revision || statusCount != ownedSource.Count)
        {
            statusRevision = controller.Revision; statusCount = ownedSource.Count;
            status.Text = FormattableString.Invariant($"Samples {ownedSource.Count:N0}; follow={controller.Following}; revision={controller.Revision}; physical={controller.Width}x{controller.Height}; CPU preparation={controller.PreparationMilliseconds:G5} ms • ") +
            (gpu?.Backend is { } backend ? $"WebGPU {(backend.IsHardware ? "hardware" : "software")}; submitted/completed {backend.Statistics.Submitted}/{backend.Statistics.Completed}; presentation queue completed={backend.PresentationStatistics.Completed}"
                : $"Skia prepared/drawn={skia?.PreparedFrames}/{skia?.RenderedFrames}");
        }
    }

    private async Task AcquireAsync()
    {
        try
        {
            if (options.Stream)
            {
                await Task.Run(async () =>
                {
                    await using var producer = new AnalogStream(options.SampleInterval, options.Samples, options.TimeOrigin);
                    for (long start = 0; start < options.Samples;)
                    {
                        stop.Token.ThrowIfCancellationRequested();
                        int count = (int)Math.Min(65536, options.Samples - start);
                        var block = new double[count]; Fill(block, start, options.Samples);
                        if (!producer.TryEnqueue(block, stop.Token, out var committed)) throw new InvalidOperationException("Single producer unexpectedly rejected a bounded block.");
                        if (await committed.ConfigureAwait(false) != AppendOutcome.Success) { stop.Token.ThrowIfCancellationRequested(); throw new InvalidOperationException("Streaming append failed."); }
                        var snapshot = producer.GetSnapshot();
                        // Exactly one acknowledged UI publication is outstanding. This is event-driven
                        // producer backpressure, with no polling or queue of retained stale snapshots.
                        await PublishAsync(snapshot, snapshot).ConfigureAwait(false);
                        start += count;
                    }
                }, stop.Token);
            }
            else
            {
                var result = await Task.Run(() =>
                {
                    IAnalogSource source;
                    if (options.Mapped is { } path) source = new MappedAnalogSource(path, options.Samples, options.SampleInterval, options.TimeOrigin);
                    else
                    {
                        var values = new double[checked((int)options.Samples)];
                        for (int start = 0; start < values.Length; start += 65536)
                        { stop.Token.ThrowIfCancellationRequested(); Fill(values.AsSpan(start, Math.Min(65536, values.Length - start)), start, options.Samples); }
                        source = new UniformAnalogSource(values, options.SampleInterval, options.TimeOrigin);
                    }
                    try { return (source, index: new AnalogEnvelopeIndex(source, cancellationToken: stop.Token)); }
                    catch { source.Dispose(); throw; }
                }, stop.Token);
                await PublishAsync(result.source, result.index).ConfigureAwait(false);
            }
            dataFinished.TrySetResult();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { dataFinished.TrySetCanceled(); }
        catch (Exception error) { dataFinished.TrySetException(error); Fail(error); }
    }
    private void Publish(IAnalogSource source, IAnalogEnvelope envelope)
    {
        if (closed || stop.IsCancellationRequested) { source.Dispose(); return; }
        var previous = ownedSource;
        if (controller.ReplaceEnvelope(envelope) != ViewportOutcome.Success) { source.Dispose(); throw new InvalidOperationException("New immutable source extents were rejected."); }
        ownedSource = source; dataLoaded = true;
        publicationRevision = controller.Revision;
        publicationPrepared = controller.PreparedFrames;
        publicationRendered = skia?.RenderedFrames ?? 0;
        publicationSubmitted = gpu?.Backend?.Statistics.Submitted ?? 0;
        // Queries are synchronous and UI-owned; no old query is active at this replacement point.
        previous.Dispose(); Refresh(); UpdateState(null, EventArgs.Empty);
    }
    private async Task PublishAsync(IAnalogSource source, IAnalogEnvelope envelope)
    {
        // Closing can stop the dispatcher before a queued callback runs. A single atomic ownership
        // transfer lets cancellation retire an unclaimed source without touching a published reader.
        using var pending = new PendingPublication(source, envelope);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (pending.Take() is { } claimed) Publish(claimed, pending.Envelope);
        }).GetTask().WaitAsync(stop.Token).ConfigureAwait(false);
    }
    private sealed class PendingPublication(IAnalogSource source, IAnalogEnvelope envelope) : IDisposable
    {
        private IAnalogSource? owned = source;
        internal IAnalogEnvelope Envelope { get; } = envelope;
        internal IAnalogSource? Take() => Interlocked.Exchange(ref owned, null);
        public void Dispose() => Interlocked.Exchange(ref owned, null)?.Dispose();
    }
    private static void Fill(Span<double> values, long start, long count)
    {
        for (int i = 0; i < values.Length; i++)
        {
            long index = start + i;
            values[i] = index == count / 2 ? 25 : index % 997 == 123 ? double.NaN : Math.Sin(index * .013) + .25 * Math.Cos(index * .0017);
        }
    }

    private async Task RunMcpAsync()
    {
        try
        {
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(120), stop.Token);
            var definitions = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(definitions)) WaveformCommandJson.ListTools(writer);
            using var tools = JsonDocument.Parse(definitions.WrittenMemory);
            await ViewportMcpHost.RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput(), async (name, args, token) =>
            {
                token.ThrowIfCancellationRequested();
                return await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    token.ThrowIfCancellationRequested();
                    if (closed) throw new OperationCanceledException(token);
                    var bytes = new ArrayBufferWriter<byte>();
                    ViewportOutcome outcome;
                    using (var writer = new Utf8JsonWriter(bytes)) outcome = WaveformCommandJson.Execute(controller, name, args, writer);
                    bool resize = name == "waveform.resize" && outcome == ViewportOutcome.Success;
                    if (resize)
                    {
                        if (controller.Width == 0 || controller.Height == 0) Window.WindowState = WindowState.Minimized;
                        else
                        {
                            Window.WindowState = WindowState.Normal;
                            Window.Width = Math.Max(1, Window.ClientSize.Width + controller.Width / Window.RenderScaling - viewport.Bounds.Width);
                            Window.Height = Math.Max(1, Window.ClientSize.Height + controller.Height / Window.RenderScaling - viewport.Bounds.Height);
                        }
                    }
                    Refresh(); UpdateState(null, EventArgs.Empty);
                    using var doc = JsonDocument.Parse(bytes.WrittenMemory);
                    if (!resize) return doc.RootElement.Clone();
                    var response = new ArrayBufferWriter<byte>();
                    using (var writer = new Utf8JsonWriter(response))
                    {
                        writer.WriteStartObject(); foreach (var property in doc.RootElement.EnumerateObject()) property.WriteTo(writer);
                        writer.WriteBoolean("nativeResizeRequested", true); writer.WriteNumber("actualWidth", Math.Ceiling(viewport.Bounds.Width * Window.RenderScaling));
                        writer.WriteNumber("actualHeight", Math.Ceiling(viewport.Bounds.Height * Window.RenderScaling));
                        writer.WriteString("resizeSemantics", "Requested native layout; actual OS-constrained dimensions become authoritative at the next frame."); writer.WriteEndObject();
                    }
                    using var resized = JsonDocument.Parse(response.WrittenMemory); return resized.RootElement.Clone();
                }).GetTask().WaitAsync(token);
            }, tools.RootElement, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception error) { Fail(error); }
        finally { if (!closed) Dispatcher.UIThread.Post(Window.Close); }
    }

    private async Task RunSmokeAsync()
    {
        try
        {
            await dataFinished.Task.WaitAsync(TimeSpan.FromMinutes(3), stop.Token);
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(30), stop.Token);
            long initialFrames = 0; int initialWidth = 0;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                initialFrames = skia?.RenderedFrames ?? checked((long)gpu!.Backend!.Statistics.Completed);
                initialWidth = controller.Width;
                if (ownedSource.Count != options.Samples) throw new InvalidOperationException("Published sample count mismatch.");
                if (options.Mapped is null && controller.Envelope.Query(0, ownedSource.Count).Maximum != 25) throw new InvalidOperationException("Known narrow spike was lost.");
                if (Execute(new(ViewportAction.Zoom, new(controller.Width / 2.0, controller.Height / 2.0), 2)) != ViewportOutcome.Success) throw new InvalidOperationException("Zoom failed.");
                if (Execute(new(ViewportAction.Pan, new(20, 10))) != ViewportOutcome.Success || controller.Following) throw new InvalidOperationException("Pan/follow failed.");
                Execute(new(ViewportAction.MoveCursor, new(controller.Width / 2.0, controller.Height / 2.0)));
                if (controller.InspectCursor() is null) throw new InvalidOperationException("Cursor sample inspection failed.");
                Execute(new(ViewportAction.SnapCursor, new(controller.Width / 2.0, controller.Height / 2.0)));
                Execute(new(ViewportAction.Undo, default)); Execute(new(ViewportAction.Redo, default));
                Execute(new(ViewportAction.Reset, default));
                if (!controller.Following) throw new InvalidOperationException("Reset did not resume follow.");
                Window.Width += 91; Window.Height += 53; UpdateState(null, EventArgs.Empty);
            });
            // Wait for the renderer's own progress events and real layout; no readiness timer/polling.
            await WaitForFrameAsync(() => controller.Width != initialWidth && (skia?.RenderedFrames ?? checked((long)gpu!.Backend!.Statistics.Completed)) > initialFrames);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (gpu is not null)
                {
                    var backend = gpu.Backend ?? throw new InvalidOperationException("No GPU backend.");
                    if (gpu.LastFailure is not null || gpu.LastStatus != RenderStatus.Success || backend.PresentationStatistics.Completed < 2) throw new InvalidOperationException($"GPU progress failed: {gpu.LastFailure}");
                    if (Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS") == "1" && Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU") != "1" && !backend.IsHardware) throw new InvalidOperationException("Physical qualification requested but adapter is software.");
                    Console.WriteLine($"Waveform smoke PASS: samples={ownedSource.Count}; backend=WebGPU; hardware={backend.IsHardware}; adapter={backend.AdapterDescription}; submitted={backend.Statistics.Submitted}; completed={backend.Statistics.Completed}; presentation-queue-completed={backend.PresentationStatistics.Completed}; physical={controller.Width}x{controller.Height}; glyphs={glyphs.Count}; CPU-preparation-ms={controller.PreparationMilliseconds:G17}; presentation-latency=unmeasured");
                }
                else
                {
                    if (skia!.RenderedTextFrames < 2 || skia.PreparedFrames < 2) throw new InvalidOperationException("Skia geometry/text progress failed.");
                    Console.WriteLine($"Waveform smoke PASS: samples={ownedSource.Count}; backend=Skia; frames={skia.RenderedFrames}; textFrames={skia.RenderedTextFrames}; physical={controller.Width}x{controller.Height}; glyphs={glyphs.Count}; CPU-preparation-ms={controller.PreparationMilliseconds:G17}; presentation-latency=unmeasured");
                }
                Window.Close();
            });
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception error) { Fail(error); }
    }
    private async Task WaitForFrameAsync(Func<bool> condition)
    {
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler handler = (_, _) => { if (condition()) changed.TrySetResult(); };
        await Dispatcher.UIThread.InvokeAsync(() => { if (gpu is not null) gpu.StateChanged += handler; else skia!.StateChanged += handler; handler(null, EventArgs.Empty); });
        try { await changed.Task.WaitAsync(TimeSpan.FromSeconds(30), stop.Token); }
        finally { if (!closed) await Dispatcher.UIThread.InvokeAsync(() => { if (gpu is not null) gpu.StateChanged -= handler; else skia!.StateChanged -= handler; }); }
    }
    private void Fail(Exception error)
    {
        Console.Error.WriteLine(error); Interlocked.Exchange(ref ViewerApplication.Failed, 1); Environment.ExitCode = 1;
        if (!closed) Dispatcher.UIThread.Post(Window.Close);
    }
}
