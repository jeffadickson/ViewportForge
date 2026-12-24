using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;
using ViewportForge.Core;
using ViewportForge.Interaction;
using ViewportForge.Skia;
namespace ViewportForge.Avalonia;

/// <summary>A native Skia viewport over UI-independent typed engineering commands. Input is converted from DIP to physical pixels.</summary>
public sealed class EngineeringViewport : Control, IDisposable
{
    private readonly ViewportFramePool pool = new();
    private bool attached, disposed;
    private int scheduled;
    private sealed class ProgressState(long generation)
    {
        internal readonly long Generation = generation;
        internal long LastPrepared = -1;
        internal int Posted;
    }
    private ProgressState progress = new(0);
    private long attachmentGeneration;
    private Point? drag;
    private Point? boxStart;
    private bool zoomBox;
    private TopLevel? topLevel;
    private long prepared, rendered, textRendered;
    private long renderedRevision = -1;
    private readonly bool traceText = Environment.GetEnvironmentVariable("VIEWPORTFORGE_TEXT_TRACE") == "1";
    private SkiaTextFrame? textFrame;
    /// <summary>Creates a viewport with the caller-owned interaction controller; access on the UI thread.</summary>
    public EngineeringViewport(IViewportFrameSource controller) { ArgumentNullException.ThrowIfNull(controller); Source = controller; Focusable = true; ClipToBounds = true; }
    /// <summary>Preserves the rectangle-controller constructor for existing clients.</summary>
    public EngineeringViewport(ViewportController controller) : this((IViewportFrameSource)controller) { }
    /// <summary>The UI-independent command and scene state.</summary>
    public IViewportFrameSource Source { get; }
    /// <summary>Rectangle controller for existing clients. Other domains use Source.</summary>
    public ViewportController Controller => Source as ViewportController ?? throw new InvalidOperationException("Use Source for a non-rectangle viewport.");
    /// <summary>Coalesced UI-thread notification posted outside rendering.</summary>
    public event EventHandler? StateChanged;
    /// <summary>Complete geometry publications prepared by this control.</summary>
    public long PreparedFrames => Interlocked.Read(ref prepared);
    /// <summary>Draw operations executed against a leased native canvas.</summary>
    public long RenderedFrames => Interlocked.Read(ref rendered);
    /// <summary>Revision of geometry most recently drawn into the native canvas; null before a draw.
    /// This fences loaded-source readiness and is not a monitor presentation timestamp.</summary>
    public ulong? RenderedRevision => RenderedFrames == 0 ? null : unchecked((ulong)Interlocked.Read(ref renderedRevision));
    /// <summary>Annotation draw operations executed against a native canvas; not a display-completion count.</summary>
    public long RenderedTextFrames => Interlocked.Read(ref textRendered);
    /// <summary>All slots retained by producer or compositor, including borrowers from earlier attachments.</summary>
    public int OutstandingBuffers => pool.OutstandingBuffers;
    /// <summary>Latest physical resize outcome. InvalidInput suppresses publication rather than using stale dimensions.</summary>
    public ViewportOutcome LastResizeOutcome { get; private set; } = ViewportOutcome.Success;
    /// <summary>Publishes a retained immutable monochrome annotation in physical pixels.
    /// The caller keeps ownership of its wrapper; null removes the annotation.</summary>
    public void SetTextFrame(SkiaTextFrame? frame)
    {
        Dispatcher.UIThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(disposed, this);
        // Acquire first: a failed retain must leave the current annotation intact.
        var replacement = frame?.Retain();
        var previous = textFrame;
        textFrame = replacement;
        previous?.Dispose();
        Schedule();
    }
    /// <summary>Dispatches the same physical-pixel command used by pointer and keyboard input.</summary>
    public ViewportOutcome Execute(ViewportCommand command) { Dispatcher.UIThread.VerifyAccess(); ObjectDisposedException.ThrowIf(disposed, this); var result = Source.Execute(command); if (result == ViewportOutcome.Success) Schedule(); return result; }
    /// <summary>Refreshes after commands dispatched through the shared automation adapter.</summary>
    public void Refresh() { Dispatcher.UIThread.VerifyAccess(); ObjectDisposedException.ThrowIf(disposed, this); Schedule(); }
    private double Scaling => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
    private WorldPoint Physical(Point point) => new(point.X * Scaling, point.Y * Scaling);
    private void Schedule()
    {
        if (!attached || disposed || Interlocked.Exchange(ref scheduled, 1) != 0) return;
        Dispatcher.UIThread.Post(() => { Interlocked.Exchange(ref scheduled, 0); if (!attached || disposed) return; InvalidateVisual(); StateChanged?.Invoke(this, EventArgs.Empty); });
    }
    // Compositor completion must wake readiness consumers even when geometry no longer
    // changes. This notification never invalidates the visual or dispatches inside Render.
    private void PostRenderProgress(ProgressState notification, long preparation)
    {
        // Only a new geometry publication wakes observers. Updating a status label can
        // repaint the same operation; notifying that repaint would form a feedback loop.
        long previous;
        do { previous = Volatile.Read(ref notification.LastPrepared); if (preparation <= previous) return; }
        while (Interlocked.CompareExchange(ref notification.LastPrepared, preparation, previous) != previous);
        if (Interlocked.Exchange(ref notification.Posted, 1) != 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref notification.Posted, 0);
            if (attached && !disposed && notification.Generation == attachmentGeneration)
                StateChanged?.Invoke(this, EventArgs.Empty);
        });
    }
    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); if (disposed) return; attachmentGeneration++; progress = new(attachmentGeneration); attached = true; pool.ResourcesAvailable += Schedule; topLevel = TopLevel.GetTopLevel(this); if (topLevel is not null) topLevel.ScalingChanged += ScalingChanged; Schedule(); }
    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { attached = false; attachmentGeneration++; drag = null; if (topLevel is not null) topLevel.ScalingChanged -= ScalingChanged; topLevel = null; pool.ResourcesAvailable -= Schedule; pool.ReleasePublication(); base.OnDetachedFromVisualTree(e); }
    private void ScalingChanged(object? sender, EventArgs e) => Schedule();
    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) { base.OnPropertyChanged(change); if (change.Property == BoundsProperty) Schedule(); }
    /// <summary>Publishes a complete immutable frame and records a retained custom draw operation.</summary>
    public override void Render(DrawingContext context)
    {
        if (disposed) return;
        var scaling = Scaling;
        int width = (int)Math.Clamp(Math.Ceiling(Bounds.Width * scaling), 0, 8192), height = (int)Math.Clamp(Math.Ceiling(Bounds.Height * scaling), 0, 8192);
        var beforeResize = Source.Revision;
        LastResizeOutcome = Source.Execute(new(ViewportAction.Resize, new(width, height)));
        if (LastResizeOutcome != ViewportOutcome.Success) return;
        if (beforeResize != Source.Revision) Schedule();
        var revision = pool.PublishedRevision;
        var priorScaling = pool.PublishedScaling;
        if (pool.TryPrepare(Source, scaling)) { if (revision != Source.Revision || priorScaling != scaling) Interlocked.Increment(ref prepared); }
        if (pool.Retain() is { } frame)
        {
            SkiaTextFrame? annotation = null;
            try
            {
                annotation = textFrame?.Retain();
                context.Custom(new Operation(this, progress, PreparedFrames, new Rect(Bounds.Size), frame.Scaling, frame, annotation));
            }
            catch
            {
                frame.Dispose();
                annotation?.Dispose();
                throw;
            }
        }
    }
    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); Focus(); var p = e.GetCurrentPoint(this); if (p.Properties.IsMiddleButtonPressed || p.Properties.IsRightButtonPressed) { drag = p.Position; e.Pointer.Capture(this); e.Handled = true; } else if (p.Properties.IsLeftButtonPressed) { if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) { boxStart = p.Position; zoomBox = e.KeyModifiers.HasFlag(KeyModifiers.Control); e.Pointer.Capture(this); } else Execute(new(e.KeyModifiers.HasFlag(KeyModifiers.Control) ? ViewportAction.ToggleSelect : ViewportAction.Select, Physical(p.Position))); e.Handled = true; } }
    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); var p = e.GetPosition(this); if (drag is { } previous) { Execute(new(ViewportAction.Pan, new((p.X - previous.X) * Scaling, (p.Y - previous.Y) * Scaling))); drag = p; } else Execute(new(e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? ViewportAction.SnapCursor : ViewportAction.MoveCursor, Physical(p))); e.Handled = true; }
    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); if (boxStart is { } start) Execute(new(zoomBox ? ViewportAction.BoxZoom : ViewportAction.BoxSelect, Physical(start), End: Physical(e.GetPosition(this)))); boxStart = null; drag = null; e.Pointer.Capture(null); }
    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); drag = null; boxStart = null; }
    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); Execute(new(ViewportAction.ClearCursor, default)); }
    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { base.OnPointerWheelChanged(e); Execute(new(ViewportAction.Zoom, Physical(e.GetPosition(this)), Math.Pow(1.15, e.Delta.Y))); e.Handled = true; }
    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e);
        var delta = e.Key switch { Key.Left => new WorldPoint(20, 0), Key.Right => new WorldPoint(-20, 0), Key.Up => new WorldPoint(0, 20), Key.Down => new WorldPoint(0, -20), _ => default };
        if (delta != default) { Execute(new(ViewportAction.Pan, delta)); e.Handled = true; return; }
        if (e.Key is Key.Add or Key.OemPlus or Key.Subtract or Key.OemMinus) { Execute(new(ViewportAction.Zoom, new(Source.Width / 2.0, Source.Height / 2.0), e.Key is Key.Add or Key.OemPlus ? 1.2 : 1 / 1.2)); e.Handled = true; return; }
        if (e.Key == Key.Escape) { Execute(new(ViewportAction.ClearCursor, default)); e.Handled = true; return; } ViewportAction? action = e.Key switch { Key.R => ViewportAction.Reset, Key.Z when e.KeyModifiers.HasFlag(KeyModifiers.Control) => ViewportAction.Undo, Key.Y when e.KeyModifiers.HasFlag(KeyModifiers.Control) => ViewportAction.Redo, _ => null }; if (action is { } a) { Execute(new(a, default)); e.Handled = true; } }
    /// <summary>Retires producer resources on the UI thread without invalidating live compositor readers.</summary>
    public void Dispose() { Dispatcher.UIThread.VerifyAccess(); if (disposed) return; disposed = true; attached = false; if (topLevel is not null) topLevel.ScalingChanged -= ScalingChanged; topLevel = null; pool.ResourcesAvailable -= Schedule; pool.Dispose(); textFrame?.Dispose(); textFrame = null; }
    private sealed class Operation(EngineeringViewport owner, ProgressState notification, long preparation, Rect bounds, double scaling, ViewportFramePool.Frame frame, SkiaTextFrame? annotation) : ICustomDrawOperation
    {
        private ViewportFramePool.Frame? retained = frame;
        private SkiaTextFrame? retainedText = annotation;
        public Rect Bounds => bounds;
        public bool HitTest(Point point) => bounds.Contains(point);
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose()
        {
            Interlocked.Exchange(ref retained, null)?.Dispose();
            Interlocked.Exchange(ref retainedText, null)?.Dispose();
        }
        public void Render(ImmediateDrawingContext context)
        {
            if (retained is null) return;
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>(); if (feature is null) return;
            using var lease = feature.Lease();
            DrawFrame(lease.SkCanvas, bounds, scaling, retained.Primitives);
            if (retainedText is { } text)
            {
                using var restore = new SKAutoCanvasRestore(lease.SkCanvas);
                lease.SkCanvas.ClipRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
                lease.SkCanvas.Scale((float)(1 / scaling));
                using var paint = new SKPaint { BlendMode = SKBlendMode.SrcOver, FilterQuality = SKFilterQuality.None };
                if (Interlocked.Increment(ref owner.textRendered) == 1 && owner.traceText)
                    Console.Error.WriteLine($"Text trace: bounds={bounds}; scaling={scaling}; matrix=({lease.SkCanvas.TotalMatrix.ScaleX},{lease.SkCanvas.TotalMatrix.ScaleY},{lease.SkCanvas.TotalMatrix.TransX},{lease.SkCanvas.TotalMatrix.TransY}); clip={lease.SkCanvas.LocalClipBounds}; glyphs={text.GlyphCount}; paint={paint.Color}");
                text.Draw(lease.SkCanvas, paint, 0, 0);
            }
            Interlocked.Exchange(ref owner.renderedRevision, unchecked((long)retained.Revision));
            Interlocked.Increment(ref owner.rendered);
            owner.PostRenderProgress(notification, preparation);
        }
    }
    /// <summary>Draws physical geometry into local DIP bounds. Explicit clipping protects neighboring controls;
    /// the canvas already carries Avalonia's visual transform. No bitmap copy or GPU readback occurs.</summary>
    public static void DrawFrame(SKCanvas canvas, Rect bounds, double scaling, ReadOnlySpan<Primitive> primitives)
    {
        if (!double.IsFinite(scaling) || scaling <= 0) throw new ArgumentOutOfRangeException(nameof(scaling));
        using var restore = new SKAutoCanvasRestore(canvas);
        canvas.ClipRect(new SKRect((float)bounds.X, (float)bounds.Y, (float)bounds.Right, (float)bounds.Bottom), SKClipOperation.Intersect, false);
        canvas.Clear(new SKColor(16, 20, 28));
        canvas.Scale((float)(1 / scaling));
        using var paint = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.SrcOver };
        SkiaCanvasPainter.Draw(canvas, paint, primitives);
    }
}
