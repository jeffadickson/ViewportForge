using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;
using ViewportForge.Engineering;

namespace ViewportForge.Experiments;

/// <summary>Bounded engineering waveform decision experiment, not a production plotting API.</summary>
internal static class WaveformDemo
{
    internal static bool Gpu, Smoke;
    internal static int Width, Height, Samples;
    internal static int Start(bool gpu, int width, int height, int sampleCount, bool smoke)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sampleCount, 1000);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(sampleCount, 10_000_000);
        Gpu = gpu; Width = width; Height = height; Samples = sampleCount; Smoke = smoke;
        return AppBuilder.Configure<WaveformApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
    }
}

internal sealed class WaveformApplication : Application
{
    public override void Initialize()
    {
        // Reuse Avalonia's control templates: otherwise the reference-cursor Button has no visible template.
        Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var scene = new WaveformScene(WaveformDemo.Samples);
            var status = new TextBlock { Foreground = Brushes.White, Margin = new Thickness(10), TextWrapping = TextWrapping.Wrap };
            var panel = new DockPanel { Background = Brushes.Black }; DockPanel.SetDock(status, Dock.Top); panel.Children.Add(status);
            var pin = new Button { Content = "Set reference at cursor (thick marker)", Margin = new Thickness(10, 0, 10, 6) };
            pin.Click += (_, _) => scene.PinReference(); DockPanel.SetDock(pin, Dock.Top); panel.Children.Add(pin);
            var view = new WaveformView(scene, WaveformDemo.Gpu); panel.Children.Add(view);
            var statusPending = false;
            var closed = false;
            var latestStatus = "";
            scene.Changed += () =>
            {
                latestStatus = scene.Status;
                if (statusPending) return;
                statusPending = true;
                // Preparation may run inside Control.Render. Avalonia forbids invalidating
                // another visual there, so publish only the latest readout after that pass.
                Dispatcher.UIThread.Post(() => { statusPending = false; if (!closed) status.Text = latestStatus; });
            };
            var window = new WaveformWindow(view) { Title = "ViewportForge waveform decision experiment", Width = WaveformDemo.Width, Height = WaveformDemo.Height, Content = panel };
            desktop.MainWindow = window;
            window.Closed += (_, _) => closed = true;
            var initialized = false;
            view.SizeChanged += (_, _) =>
            {
                if (!initialized && view.Bounds.Width > 0) { initialized = true; scene.Initialize(view.Bounds.Width, view.Bounds.Height); }
                else scene.Resize(view.Bounds.Width, view.Bounds.Height);
            };
            if (WaveformDemo.Smoke)
            {
                scene.VerifyDataQueries();
                var ticks = 0; long before = 0; var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                timer.Tick += (_, _) =>
                {
                    ticks++;
                    if (ticks == 1)
                    {
                        before = view.Frames;
                        var anchor = scene.CursorWorld; scene.Zoom(1);
                        if (Math.Abs(scene.CursorWorld - anchor) > .001) throw new InvalidOperationException("Cursor anchored zoom invariant failed");
                        var center = scene.Camera.Center; scene.Pan(30);
                        if (scene.Camera.Center == center) throw new InvalidOperationException("Pan did not change camera");
                        scene.PinReference(); scene.Cursor(scene.ViewWidth * .6);
                        if (scene.MeasurementDelta == 0) throw new InvalidOperationException("Measurement cursor interval did not change");
                        window.Width += 137; window.Height += 61;
                    }
                    if (ticks == 2)
                    {
                        scene.TryPrepareFrame(); var queries = scene.EnvelopeQueries;
                        var dataRevision = scene.DataRevision;
                        for (var i = 0; i < 100; i++) scene.Cursor(i);
                        scene.TryPrepareFrame();
                        if (scene.EnvelopeQueries != queries || scene.DataRevision != dataRevision)
                            throw new InvalidOperationException("Cursor input rebuilt waveform data");
                        Console.WriteLine("Waveform smoke capture-ready: cursor burst prepared");
                    }
                    if (ticks < 3) return;
                    timer.Stop();
                    if (before < 1 || view.Frames <= before || scene.Commands < 3 || scene.RectangleCount < 2 || view.Resizes < 2)
                        throw new InvalidOperationException("Waveform smoke: render/input/resize missing");
                    window.Close();
                    if (RawGpuProbe.LiveReferences != 0 || NativeCompletion.LiveStates != 0) throw new InvalidOperationException("Waveform ownership imbalance");
                    Console.WriteLine($"Waveform smoke PASS: frames={view.Frames}; resizes={view.Resizes}; commands={scene.Commands}; rectangles={scene.RectangleCount}; samples={WaveformDemo.Samples}; queries={scene.EnvelopeQueries}; data-revisions={scene.DataRevision}; overlay-revisions={scene.OverlayRevision}; CPU-buffers-outstanding={scene.BuffersOutstanding}; native-cleanup=balanced; zoom=cursor-anchored; axis=seconds-at-1e12,amplitude[-5,+5]");
                };
                window.Closed += (_, _) => timer.Stop(); timer.Start();
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class WaveformWindow(WaveformView view) : Window
{
    protected override void OnClosing(WindowClosingEventArgs e) { base.OnClosing(e); if (!e.Cancel) view.Stop(); }
}

/// <summary>Thin shared pointer adapter; native rendering is delegated to an owned child.</summary>
internal sealed class WaveformView : Grid
{
    private readonly WaveformScene scene;
    private readonly WaveformGpuHost? gpu;
    private readonly WaveformSkiaView? skia;
    private double? drag;
    internal long Frames => gpu?.Frames ?? skia!.Frames;
    internal int Resizes { get; private set; }
    internal WaveformView(WaveformScene scene, bool native)
    {
        this.scene = scene; Background = Brushes.Black;
        if (native) { gpu = new WaveformGpuHost(scene); Children.Add(gpu); }
        else { skia = new WaveformSkiaView(scene); Children.Add(skia); }
        SizeChanged += (_, _) => Resizes++;
        PointerWheelChanged += (_, e) => { scene.Cursor(e.GetPosition(this).X); scene.Zoom(Math.Sign(e.Delta.Y)); e.Handled = true; };
        PointerPressed += (_, e) => { drag = e.GetPosition(this).X; e.Pointer.Capture(this); };
        PointerReleased += (_, e) => { drag = null; e.Pointer.Capture(null); };
        PointerMoved += (_, e) => { var x = e.GetPosition(this).X; if (drag is { } old) { scene.Pan(x - old); drag = x; } scene.Cursor(x); };
    }
    internal void Stop() { gpu?.Stop(); scene.Dispose(); }
}

internal sealed class WaveformSkiaView : Control
{
    private readonly WaveformScene scene;
    internal WaveformSkiaView(WaveformScene scene) { this.scene = scene; }
    private volatile bool attached;
    private int scheduled;
    private void Schedule()
    {
        if (!attached || Interlocked.Exchange(ref scheduled, 1) != 0) return;
        Dispatcher.UIThread.Post(() => { Interlocked.Exchange(ref scheduled, 0); if (attached) InvalidateVisual(); });
    }
    internal long Frames;
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); attached = true; scene.Invalidated += Schedule; scene.ResourcesAvailable += Schedule; }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { attached = false; scene.Invalidated -= Schedule; scene.ResourcesAvailable -= Schedule; base.OnDetachedFromVisualTree(e); }
    public override void Render(DrawingContext context) => context.Custom(new Operation(this, new Rect(Bounds.Size), scene));
    internal sealed class Operation : ICustomDrawOperation
    {
        private readonly WaveformSkiaView owner;
        private readonly Rect bounds;
        private WaveformGeometryPool.Slot? geometry;
        private readonly IrregularWorkload.Instance firstOverlay, secondOverlay;
        private readonly int overlayCount;
        internal Operation(WaveformSkiaView owner, Rect bounds, WaveformScene scene)
        {
            this.owner = owner; this.bounds = bounds;
            geometry = scene.RetainGeometry();
            var overlays = scene.OverlayGeometry; overlayCount = overlays.Length;
            if (overlayCount > 0) firstOverlay = overlays[0];
            if (overlayCount > 1) secondOverlay = overlays[1];
        }
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() => Interlocked.Exchange(ref geometry, null)?.Release();
        public void Render(ImmediateDrawingContext context)
        {
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>(); if (feature is null) return;
            using var lease = feature.Lease(); Draw(lease.SkCanvas);
            Interlocked.Increment(ref owner.Frames);
        }
        internal void Draw(SKCanvas canvas)
        {
            ObjectDisposedException.ThrowIf(geometry is null, this);
            using var restore = new SKAutoCanvasRestore(canvas);
            // A leased canvas carries the visual transform but need not be clipped to
            // this control. Clear must never erase surrounding engineering readouts.
            canvas.ClipRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
            using var paint = new SKPaint { Color = new SKColor(26, 230, 153), IsAntialias = false };
            canvas.Clear(new SKColor(8, 10, 15));
            foreach (var r in geometry.Geometry)
                canvas.DrawRect(r.X * (float)bounds.Width, r.Y * (float)bounds.Height, r.Width * (float)bounds.Width, r.Height * (float)bounds.Height, paint);
            if (overlayCount > 0) DrawOverlay(firstOverlay);
            if (overlayCount > 1) DrawOverlay(secondOverlay);
            void DrawOverlay(IrregularWorkload.Instance r) => canvas.DrawRect(r.X * (float)bounds.Width, r.Y * (float)bounds.Height, r.Width * (float)bounds.Width, r.Height * (float)bounds.Height, paint);
        }
    }
}
internal sealed class WaveformGpuHost(WaveformScene scene) : NativeControlHost
{
    private RawGpuProbe? renderer;
    private X11Window? x11;
    private NativeWindow.WheelAdapter? input;
    private nint hwnd;
    private int width, height, uploadedRevision = -1, uploadedOverlay = -1;
    private double? drag;
    internal long Frames;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        try
        {
            if (OperatingSystem.IsLinux())
            {
                x11 = new X11Window(1280, 720, parent.Handle);
                x11.Wheel = scene.Zoom;
                x11.Pointer = Pointer;
                renderer = new RawGpuProbe(1280, 720, 8194, hwnd: x11.Handle, uploaded: true, xDisplay: x11.Display);
            }
            else if (OperatingSystem.IsWindows())
            {
                hwnd = NativeWindow.Create(parent.Handle, 1280, 720);
                input = NativeWindow.AttachWheel(hwnd, scene.Zoom, Observe);
                renderer = new RawGpuProbe(1280, 720, 8194, hwnd: hwnd, uploaded: true);
            }
            else throw new PlatformNotSupportedException("Waveform native child supports Windows/X11");
            timer.Tick += Tick; timer.Start();
            return new PlatformHandle(x11?.Handle ?? hwnd, x11 is null ? "HWND" : "XID");
        }
        catch { Stop(); input?.Dispose(); x11?.Dispose(); if (hwnd != 0) NativeWindow.DestroyWindow(hwnd); throw; }
    }
    private void Observe(uint message, nuint wParam, nint lParam)
    {
        if (message == 0x201) NativeWindow.SetCapture(hwnd);
        if (message == 0x202) NativeWindow.ReleaseCapture();
        if (message == 0x215) drag = null;
        var x = (short)((long)lParam & 65535);
        if (message is 0x201 or 0x202 or 0x200) Pointer(x, 0, message == 0x201 ? true : message == 0x202 ? false : null);
    }
    private void Pointer(int x, int y, bool? pressed)
    {
        var scale = (VisualRoot as Window)?.RenderScaling ?? 1;
        var pixel = x / scale;
        if (pressed == true) { drag = pixel; scene.Cursor(pixel); return; }
        if (pressed == false) { drag = null; scene.Cursor(pixel); return; }
        if (drag is { } old) { scene.Pan(pixel - old); drag = pixel; }
        scene.Cursor(pixel);
    }
    private void Tick(object? sender, EventArgs e)
    {
        if (renderer is null || VisualRoot is Window { WindowState: WindowState.Minimized }) return;
        input?.ThrowIfFaulted();
        int w, h;
        if (x11 is not null) { if (!x11.Pump()) return; x11.GetSize(out w, out h); }
        else { if (!NativeWindow.GetClientRect(hwnd, out var r)) return; w = r.Right; h = r.Bottom; }
        if (w < 1 || h < 1 || scene.RectangleCount == 0) return;
        if (w != width || h != height) { renderer.Resize(w, h); width = w; height = h; uploadedRevision = -1; uploadedOverlay = -1; }
        // The waveform and cursor ranges have independent revisions; idle frames reuse both.
        scene.TryPrepareFrame();
        if (uploadedRevision != scene.DataRevision) { renderer.UpdateInstanceRange(0, scene.DataGeometry); uploadedRevision = scene.DataRevision; }
        if (uploadedOverlay != scene.OverlayRevision) { renderer.UpdateInstanceRange(8192, scene.OverlayGeometry); uploadedOverlay = scene.OverlayRevision; }
        renderer.SetInstanceLayers(scene.DataGeometry.Length, 8192, scene.OverlayGeometry.Length);
        if (renderer.Render(false)) Frames++;
    }
    internal void Stop()
    {
        timer.Stop(); timer.Tick -= Tick;
        if (renderer is not null) Console.WriteLine($"Waveform GPU changed-range uploads={renderer.UpdateUploadBytes}B (excludes initialization); overlay maximum=32B/publication");
        renderer?.Dispose(); renderer = null;
    }
    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        try { Stop(); }
        finally { input?.Dispose(); input = null; if (x11 is not null) { x11.Dispose(); x11 = null; } else if (hwnd != 0 && NativeWindow.IsWindow(hwnd)) NativeWindow.DestroyWindow(hwnd); hwnd = 0; }
    }
}
