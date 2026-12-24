using System.Buffers;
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
using ViewportForge.Interaction;
using ViewportForge.Rendering;
using ViewportForge.Text;

GalleryApplication.Smoke = args.Contains("--smoke");
GalleryApplication.Gpu = args.Contains("--gpu");
GalleryApplication.Mcp = args.Contains("--mcp");
if (GalleryApplication.Smoke && GalleryApplication.Mcp) throw new ArgumentException("Smoke logs and MCP cannot share stdout.");
var exitCode = AppBuilder.Configure<GalleryApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
return exitCode != 0 ? exitCode : Environment.ExitCode;

/// <summary>Interactive engineering gallery; UI and MCP dispatch the same typed controller commands.</summary>
public sealed class GalleryApplication : Application
{
    /// <summary>Runs deterministic resize, command and resource-cleanup smoke checks.</summary>
    public static bool Smoke { get; set; }
    /// <summary>Selects the Windows native-child WebGPU presentation path.</summary>
    public static bool Gpu { get; set; }
    /// <summary>Exposes the shared command registry over bounded MCP stdio.</summary>
    public static bool Mcp { get; set; }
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
            if (Gpu && !OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Use the Skia gallery on this platform; --gpu currently requires Windows HWND.");
            const double epoch = 1e12;
            var items = new WorldRectangle[120];
            for (int i = 0; i < items.Length; i++) items[i] = new(i, epoch + i % 12 * 20, epoch + i / 12 * 20, 12, 10);
            var controller = new ViewportController(items, new Camera2D(new(epoch - 20, epoch - 20), 2));
            EngineeringViewport? skia = Gpu ? null : new(controller);
            WebGpuViewportHost? gpu = Gpu ? new(controller) : null;
            Control viewport = (Control?)gpu ?? skia!;
            ViewportOutcome Execute(ViewportCommand command) => gpu?.Execute(command) ?? skia!.Execute(command);
            void SetText(SkiaTextFrame frame) { if (gpu != null) gpu.SetTextFrame(frame); else skia!.SetTextFrame(frame); }
            var cache = new AvaloniaGlyphCache();
            var status = new TextBlock { Margin = new Thickness(12, 6), TextWrapping = TextWrapping.Wrap };
            var help = new TextBlock { Margin = new Thickness(12, 6), TextWrapping = TextWrapping.Wrap,
                Text = "Middle/right drag: pan • wheel: zoom • click: select • Ctrl click: toggle • Shift drag: box select • Ctrl+Shift drag: box zoom • Alt: snap • R: reset • Ctrl+Z/Y: undo/redo" };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 4), Spacing = 8 };
            foreach (var action in new[] { ViewportAction.Reset, ViewportAction.Undo, ViewportAction.Redo, ViewportAction.ClearCursor })
            {
                var button = new Button { Content = action.ToString() };
                button.Click += (_, _) => Execute(new(action, default)); buttons.Children.Add(button);
            }
            var panel = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(10, 16, 24)) };
            foreach (var control in new Control[] { help, buttons, status }) { DockPanel.SetDock(control, Dock.Top); panel.Children.Add(control); }
            panel.Children.Add(viewport);
            ulong labelsRevision = ulong.MaxValue;
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void UpdateState(object? sender, EventArgs args)
            {
                // Numeric labels retain full double origins and explicitly label relative offsets.
                if (labelsRevision != controller.Revision && controller.Width > 0 && controller.Height > 0)
                {
                    int w = controller.Width, h = controller.Height;
                    bool cursorInBounds = controller.CursorVisible && controller.CursorPosition.X >= 0 && controller.CursorPosition.Y >= 0
                        && controller.CursorPosition.X < w && controller.CursorPosition.Y < h;
                    // Finite physical input can still overflow world conversion outside the safe viewport.
                    // Offscreen data is explicitly unknown rather than substituted with a zero world value.
                    var cursor = cursorInBounds ? controller.Camera.Unproject(controller.CursorPosition) : default;
                    TextLabel[] labels = [
                        new(FormattableString.Invariant($"X origin {controller.Camera.Origin.X:G17}; Y origin {controller.Camera.Origin.Y:G17}"), 8, 4),
                        new(FormattableString.Invariant($"ΔX +{w / 2 / controller.Camera.Scale:G6}"), w / 2, 30),
                        new(FormattableString.Invariant($"ΔY +{h / 2 / controller.Camera.Scale:G6}"), 8, h / 2),
                        new(cursorInBounds ? FormattableString.Invariant($"Cursor ({cursor.X:G17}, {cursor.Y:G17})") : controller.CursorVisible ? "Cursor outside viewport" : "−1.25 µs   Ω   ΔV   25°C   e\u0301", 8, Math.Max(50, h - 40))];
                    var result = cache.TryPrepareLabels(labels, 20, out var frame);
                    if (result != TextStatus.Success || frame == null) throw new InvalidOperationException($"Axis text preparation: {result}");
                    using (frame) SetText(frame);
                    labelsRevision = controller.Revision;
                }
                double physicalWidth = viewport.Bounds.Width * windowScale(), physicalHeight = viewport.Bounds.Height * windowScale();
                if (gpu is { LastStatus: RenderStatus.DeviceLost or RenderStatus.InvalidInput })
                    ready.TrySetException(new InvalidOperationException(gpu.LastFailure ?? "GPU startup rejected the viewport frame."));
                if (physicalWidth > 1 && physicalHeight > 1 && Math.Abs(controller.Width - physicalWidth) <= 1
                    && Math.Abs(controller.Height - physicalHeight) <= 1 && (gpu?.Backend?.Statistics.Submitted > 0 || skia?.PreparedFrames > 0)) ready.TrySetResult();
                status.Text = FormattableString.Invariant($"Scale={controller.Camera.Scale:G6} px/unit; selected={controller.SelectedCount}; revision={controller.Revision}; glyphs={cache.Count} • ") +
                    (gpu?.Backend is { } backend ? $"WebGPU {(backend.IsHardware ? "hardware" : "software")} submitted/completed={backend.Statistics.Submitted}/{backend.Statistics.Completed}; uploads={backend.Statistics.UploadedBytes}; GPU payload={backend.Statistics.ResourceBytes}; present queued/completed={backend.PresentationStatistics.Submitted}/{backend.PresentationStatistics.Completed}; status={gpu.LastStatus}" : $"Skia prepared/drawn={skia?.PreparedFrames}/{skia?.RenderedFrames}");
            }
            if (gpu != null) gpu.StateChanged += UpdateState; else skia!.StateChanged += UpdateState;
            var window = new Window { Title = "ViewportForge interactive gallery", Width = 1024, Height = 600, Content = panel };
            double windowScale() => TopLevel.GetTopLevel(viewport)?.RenderScaling ?? 1;
            using var startupDocument = JsonDocument.Parse("{}");
            var stop = new CancellationTokenSource();
            Task? automation = null;
            window.Opened += (_, _) =>
            {
                UpdateState(null, EventArgs.Empty);
                if (!Mcp) return;
                automation = Task.Run(async () =>
                {
                    try
                    {
                        // Native AOT can start MCP before the HWND leaves its initial 1x1 size.
                        // Await actual layout/frame publication rather than racing commands or polling.
                        await ready.Task.WaitAsync(TimeSpan.FromSeconds(30), stop.Token);
                        await ViewportMcpHost.RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput(), async (name, arguments, token) =>
                        {
                            token.ThrowIfCancellationRequested();
                            return await Dispatcher.UIThread.InvokeAsync(() =>
                            {
                                token.ThrowIfCancellationRequested();
                                var bytes = new ArrayBufferWriter<byte>();
                                ViewportOutcome outcome;
                                using (var writer = new Utf8JsonWriter(bytes)) outcome = ViewportCommandJson.Execute(controller, name, arguments, writer);
                                // The controller validates physical dimensions; the desktop adapter requests
                                // matching native layout. OS constraints/layout settle asynchronously.
                                bool nativeResize = name == "viewport.resize" && outcome == ViewportOutcome.Success;
                                if (nativeResize)
                                {
                                    if (controller.Width == 0 || controller.Height == 0) window.WindowState = WindowState.Minimized;
                                    else
                                    {
                                        window.WindowState = WindowState.Normal;
                                        double scale = window.RenderScaling;
                                        window.Width = Math.Max(1, window.ClientSize.Width + controller.Width / scale - viewport.Bounds.Width);
                                        window.Height = Math.Max(1, window.ClientSize.Height + controller.Height / scale - viewport.Bounds.Height);
                                    }
                                }
                                skia?.Refresh(); UpdateState(null, EventArgs.Empty);
                                using var document = JsonDocument.Parse(bytes.WrittenMemory);
                                if (!nativeResize) return document.RootElement.Clone();
                                var resized = new ArrayBufferWriter<byte>();
                                using (var writer = new Utf8JsonWriter(resized))
                                {
                                    writer.WriteStartObject();
                                    foreach (var property in document.RootElement.EnumerateObject()) property.WriteTo(writer);
                                    writer.WriteBoolean("nativeResizeRequested", true);
                                    writer.WriteNumber("actualWidth", Math.Ceiling(viewport.Bounds.Width * window.RenderScaling));
                                    writer.WriteNumber("actualHeight", Math.Ceiling(viewport.Bounds.Height * window.RenderScaling));
                                    writer.WriteString("resizeSemantics", "Native layout requested; actual OS-constrained dimensions become authoritative at the next frame.");
                                    writer.WriteEndObject();
                                }
                                using var response = JsonDocument.Parse(resized.WrittenMemory);
                                return response.RootElement.Clone();
                            });
                        }, stop.Token);
                    }
                    catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
                    finally { Dispatcher.UIThread.Post(window.Close); }
                });
            };
            window.Closed += (_, _) =>
            {
                stop.Cancel(); gpu?.Dispose(); skia?.Dispose(); cache.Dispose();
                // Observe completion without blocking the UI thread on stream cancellation.
                if (automation != null) _ = automation.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default); else stop.Dispose();
            };
            desktop.MainWindow = window;
            if (Smoke)
            {
                int ticks = 0;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                timer.Tick += (_, _) =>
                {
                    ticks++;
                    if (ticks == 1)
                    {
                        if (Execute(new(ViewportAction.Zoom, new(100, 90), 1.25)) != ViewportOutcome.Success) throw new InvalidOperationException("Zoom failed");
                        Execute(new(ViewportAction.Pan, new(20, 10)));
                        var target = controller.Camera.Project(new(epoch + 6, epoch + 5));
                        Execute(new(ViewportAction.Select, target));
                        if (controller.SelectedId != 0) throw new InvalidOperationException("Selection failed");
                        Execute(new(ViewportAction.Undo, default)); Execute(new(ViewportAction.Redo, default));
                        Execute(new(ViewportAction.SnapCursor, target));
                        window.Width += 91; window.Height += 53;
                    }
                    UpdateState(null, EventArgs.Empty);
                    if (ticks == 2) Console.WriteLine($"Interactive gallery capture-ready: client={window.ClientSize}; scaling={window.RenderScaling}; backend={(Gpu ? "WebGPU" : "Skia")}");
                    if (ticks < 4) return;
                    timer.Stop();
                    if (gpu != null)
                    {
                        var backend = gpu.Backend ?? throw new InvalidOperationException("No GPU backend");
                        if (Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS") == "1" && Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU") != "1" && !backend.IsHardware) throw new InvalidOperationException("Physical GPU qualification requested but the gallery selected a software adapter.");
                        if (gpu.LastFailure != null || gpu.LastStatus != RenderStatus.Success || backend.Statistics.Completed < 2 || backend.PresentationStatistics.Completed < 2) throw new InvalidOperationException($"GPU progress failed: {gpu.LastStatus}; {gpu.LastFailure}");
                        Console.WriteLine($"Interactive gallery smoke PASS: backend=WebGPU; hardware={backend.IsHardware}; adapter={backend.AdapterDescription}; submitted={backend.Statistics.Submitted}; completed={backend.Statistics.Completed}; presentation-completed={backend.PresentationStatistics.Completed}; glyphs={cache.Count}; presentation-latency=unmeasured");
                    }
                    else
                    {
                        if (skia!.RenderedFrames < 2 || skia.RenderedTextFrames < 2 || skia.PreparedFrames < 2) throw new InvalidOperationException("Skia progress failed");
                        Console.WriteLine($"Interactive gallery smoke PASS: backend=Skia; frames={skia.RenderedFrames}; textFrames={skia.RenderedTextFrames}; prepared={skia.PreparedFrames}; glyphs={cache.Count}; presentation-latency=unmeasured");
                    }
                    window.Close();
                };
                window.Closed += (_, _) => timer.Stop(); timer.Start();
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
