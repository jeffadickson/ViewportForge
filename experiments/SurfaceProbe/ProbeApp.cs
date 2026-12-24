using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;
using System.Diagnostics;
namespace ViewportForge.Experiments;
/// <summary>Avalonia adapter experiment. Native child mode intentionally exposes overlay limitations.</summary>
internal sealed class ProbeApp : Application
{
    internal static bool Gpu; internal static bool Smoke;
    internal static bool Uploaded;
    internal static int Count = 16384; internal static int RequestedWidth = 1280, RequestedHeight = 720;
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var interaction = new ProbeInteraction(Count);
            var status = new TextBlock { Text = "M1 experimental adapter: pointer wheel changes visible count; resize the window.", Foreground = Brushes.White, Margin = new Thickness(12) };
            var panel = new DockPanel { Background = Brushes.Black }; DockPanel.SetDock(status, Dock.Top); panel.Children.Add(status);
            Control view = Gpu ? new GpuHost(interaction) : new SkiaView(interaction);
            panel.Children.Add(view);
            var window = new ProbeWindow(view as GpuHost) { Title = "ViewportForge M1 - " + (Gpu ? "WebGPU" : "Skia"), Width = RequestedWidth, Height = RequestedHeight, Content = panel };
            desktop.MainWindow = window;
            window.Opened += async (_, _) =>
            {
                Console.WriteLine(FormattableString.Invariant($"desktop-layout client-dip={window.ClientSize}; render-scaling={window.RenderScaling}; workload={(Uploaded ? "persistent-irregular" : "procedural-grid")}"));
                await CompositionCapabilities.WriteAsync(view);
            };
            window.Closed += (_, _) => { if (view is SkiaView skia) skia.Measurements.Write("Skia-lease-draw-return"); };
            if (Smoke)
            {
                var ticks = 0; long initialFrames = 0, suspendedFrames = 0, restoreFrames = 0; int initialResizes = 0; var initialCount = interaction.Count;
                var smoke = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                smoke.Tick += (_, _) =>
                {
                    ticks++;
                    long Frames() => view is GpuHost gpu ? gpu.Frames : ((SkiaView)view).Frames;
                    int Resizes() => view is GpuHost gpu ? gpu.Resizes : ((SkiaView)view).Resizes;
                    if (ticks == 1)
                    {
                        initialFrames = Frames(); initialResizes = Resizes();
                        window.Width = window.Width < 1500 ? 1600 : 1000; window.Height = 900;
                        // The native smoke traverses WM_MOUSEWHEEL and the same command handler as physical input.
                        if (view is GpuHost gpu) gpu.InjectWheel(-1); else ((SkiaView)view).ApplyWheel(-1);
                    }
                    if (ticks == 2)
                    {
                        void CancelClose(object? sender, WindowClosingEventArgs args) => args.Cancel = true;
                        window.Closing += CancelClose;
                        window.Close();
                        window.Closing -= CancelClose;
                        if (!window.IsVisible || view is GpuHost { Stopped: true }) throw new InvalidOperationException("Cancelled close stopped the live adapter");
                        window.WindowState = WindowState.Minimized;
                        suspendedFrames = Frames();
                    }
                    if (ticks == 3)
                    {
                        if (Gpu && Frames() != suspendedFrames) throw new InvalidOperationException("GPU submitted while minimized");
                        restoreFrames = Frames(); window.WindowState = WindowState.Normal;
                    }
                    if (ticks != 5) return;
                    smoke.Stop();
                    if (initialFrames < 1 || Frames() <= initialFrames || Frames() <= restoreFrames || Resizes() <= initialResizes || interaction.Commands != 1 || interaction.Count != Math.Max(1, initialCount - 128))
                        throw new InvalidOperationException($"Desktop smoke failed: frames={Frames()}, initial={initialFrames}, resizes={Resizes()}/{initialResizes}, commands={interaction.Commands}, count={interaction.Count}");
                    var finalScaling = window.RenderScaling;
                    window.Close();
                    if (view is GpuHost stopped && (!stopped.Stopped || RawGpuProbe.LiveReferences != 0 || NativeCompletion.LiveStates != 0)) throw new InvalidOperationException("Desktop native cleanup failed");
                    Console.WriteLine($"Desktop smoke PASS: frames={Frames()}; resizes={Resizes()}; command={ProbeInteraction.CommandId}; count={interaction.Count}; cancelled-close=passed; minimize-restore=exercised; cleanup=passed; input={(Gpu ? (OperatingSystem.IsWindows() ? "WM_MOUSEWHEEL" : "XSendEvent-ButtonPress") : "shared command adapter")}; render-scaling-before-close={finalScaling}");
                };
                window.Closed += (_, _) => smoke.Stop(); smoke.Start();
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
/// <summary>Stops native work only after all closing handlers have accepted the close.</summary>
internal sealed class ProbeWindow(GpuHost? host) : Window
{
    protected override void OnClosing(WindowClosingEventArgs e) { base.OnClosing(e); if (!e.Cancel) host?.StopRendering(); }
}
internal sealed class GpuHost : NativeControlHost
{
    private RawGpuProbe? renderer;
    private nint hwnd;
    private NativeWindow.WheelAdapter? input;
    private X11Window? x11;
    private int width, height;
    internal long Frames { get; private set; }
    internal int Resizes { get; private set; }
    internal bool Stopped => renderer is null;
    private readonly ProbeInteraction interaction;
    private readonly DispatcherTimer timer;
    private readonly FrameMeasurements measurements = new();
    internal GpuHost(ProbeInteraction interaction) { this.interaction = interaction; timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => Frame()); }
    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if (OperatingSystem.IsLinux())
        {
            if (parent.HandleDescriptor != "XID") throw new PlatformNotSupportedException($"Expected X11 parent XID, got {parent.HandleDescriptor}");
            x11 = new X11Window(1280, 720, parent.Handle);
            try
            {
                x11.Wheel = direction => renderer?.SetCount(interaction.Execute(new(direction)));
                renderer = new RawGpuProbe(1280, 720, interaction.Count, hwnd: x11.Handle, uploaded: ProbeApp.Uploaded, xDisplay: x11.Display);
                timer.Start(); return new PlatformHandle(x11.Handle, "XID");
            }
            catch { x11.Dispose(); x11 = null; throw; }
        }
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Native child trial supports Windows and Linux X11");
        hwnd = NativeWindow.Create(parent.Handle, 1280, 720);
        try
        {
            input = NativeWindow.AttachWheel(hwnd, direction => renderer?.SetCount(interaction.Execute(new(direction))));
            renderer = new RawGpuProbe(1280, 720, interaction.Count, hwnd: hwnd, uploaded: ProbeApp.Uploaded);
            timer.Start(); return new PlatformHandle(hwnd, "HWND");
        }
        catch { input?.Dispose(); input = null; NativeWindow.DestroyWindow(hwnd); hwnd = 0; throw; }
    }
    internal void InjectWheel(int direction)
    {
        if (x11 is not null) x11.InjectWheel(direction);
        else NativeWindow.SendMessage(hwnd, 0x020A, unchecked((nuint)(uint)((direction * 120) << 16)), 0);
    }
    private void Frame()
    {
        if (renderer is null || VisualRoot is Window { WindowState: WindowState.Minimized }) return;
        input?.ThrowIfFaulted();
        int w, h;
        if (x11 is not null) { if (!x11.Pump()) return; x11.GetSize(out w, out h); }
        else { if (hwnd == 0 || !NativeWindow.GetClientRect(hwnd, out var r)) return; w = r.Right; h = r.Bottom; }
        if (w < 1 || h < 1) return;
        if (width != w || height != h)
        {
            renderer.Resize(w, h); width = w; height = h; Resizes++;
            Console.WriteLine(FormattableString.Invariant($"native-child-layout physical={w}x{h}; bounds-dip={Bounds.Size}; scaling={(VisualRoot as Window)?.RenderScaling}"));
        }
        var before = GC.GetAllocatedBytesForCurrentThread(); var start = Stopwatch.GetTimestamp();
        if (renderer.Render(false))
        {
            measurements.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before); Frames++;
        }
    }
    internal void StopRendering()
    {
        timer.Stop(); var owned = renderer; renderer = null;
        if (owned is not null) { try { owned.Dispose(); } finally { measurements.Write("WebGPU-encode-submit-present-return"); } }
    }
    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        try { StopRendering(); }
        finally
        {
            input?.Dispose(); input = null; hwnd = 0;
            if (x11 is not null) { x11.Dispose(); x11 = null; }
            else if (OperatingSystem.IsWindows() && NativeWindow.IsWindow(control.Handle))
            {
                NativeWindow.DestroyWindow(control.Handle);
            }
        }
    }
}
internal sealed class SkiaView : Control
{
    private readonly ProbeInteraction interaction;
    private readonly IrregularWorkload.Instance[] instances = ProbeApp.Uploaded ? SkiaWorkload.PrepareInstances() : [];
    internal long Frames;
    internal FrameMeasurements Measurements { get; } = new();
    internal int Resizes { get; private set; }
    internal SkiaView(ProbeInteraction interaction)
    {
        this.interaction = interaction;
        PointerWheelChanged += (_, e) => { ApplyWheel(Math.Sign(e.Delta.Y)); e.Handled = true; };
        SizeChanged += (_, _) => Resizes++;
    }
    internal void ApplyWheel(int direction) { interaction.Execute(new(direction)); InvalidateVisual(); }
    public override void Render(DrawingContext context) => context.Custom(new DrawOperation(this, new Rect(Bounds.Size), interaction.Count));
    private sealed class DrawOperation(SkiaView owner, Rect bounds, int count) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }
        public void Render(ImmediateDrawingContext context)
        {
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (feature is null) return;
            var before = GC.GetAllocatedBytesForCurrentThread(); var start = Stopwatch.GetTimestamp();
            using (var lease = feature.Lease())
            using (var paint = new SKPaint { Color = new SKColor(26, 230, 153), IsAntialias = false })
                SkiaWorkload.Draw(lease.SkCanvas, paint, (float)bounds.Width, (float)bounds.Height, count, owner.instances);
            owner.Measurements.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before);
            Interlocked.Increment(ref owner.Frames);
        }
    }
}
