using ViewportForge.Engineering;
namespace ViewportForge.Experiments;
/// <summary>Owns synthetic data, the double camera and bounded viewport geometry shared by both adapters.</summary>
internal sealed class WaveformScene : IDisposable
{
    // Time is seconds, relative to a deliberately large epoch. Float conversion happens only after projection.
    internal const double Origin = 1e12, Delta = .001;
    private readonly double[] samples;
    private readonly UniformWaveform waveform;
    private readonly EnvelopeBucket[] buckets = new EnvelopeBucket[8192];
    private readonly WaveformGeometryPool pool = new();
    private WaveformGeometryPool.Slot? published;
    private readonly IrregularWorkload.Instance[] overlays = new IrregularWorkload.Instance[2];
    private bool dataDirty = true, overlayDirty = true, disposed;
    private int rectangleCount, overlayCount, bins, unknown;
    private string status = "";
    internal int RectangleCount { get { if (!disposed) TryPrepareFrame(); return rectangleCount; } }
    internal int DataRevision { get; private set; }
    internal int OverlayRevision { get; private set; }
    internal long EnvelopeQueries { get; private set; }
    internal int BuffersOutstanding => pool.Outstanding;
    internal Camera1D PublishedCamera { get; private set; } = null!;
    internal ReadOnlySpan<IrregularWorkload.Instance> DataGeometry => published is null ? [] : published.Geometry;
    internal ReadOnlySpan<IrregularWorkload.Instance> OverlayGeometry => overlays.AsSpan(0, overlayCount);
    internal WaveformGeometryPool.Slot RetainGeometry() { TryPrepareFrame(); var slot = published ?? throw new InvalidOperationException("No published frame"); slot.Retain(); return slot; }
    internal event Action? Invalidated;
    internal event Action? ResourcesAvailable;
    private void Dirty(bool data) { ObjectDisposedException.ThrowIf(disposed, this); dataDirty |= data; overlayDirty = true; Invalidated?.Invoke(); }
    private static void Finite(double value) { if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value)); }
    internal Camera1D Camera;
    internal int Revision, Commands;
    internal double CursorPixel;
    internal double ReferenceWorld = Origin;
    internal double MeasurementDelta => CursorWorld - ReferenceWorld;
    internal double ViewWidth = 1, ViewHeight = 1;
    internal string Status { get { TryPrepareFrame(); return status; } }
    internal Action? Changed;
    internal WaveformScene(int count)
    {
        pool.Available = () => { if (!disposed) ResourcesAvailable?.Invoke(); };
        samples = new double[count];
        for (var i = 0; i < count; i++)
            samples[i] = i % 100003 < Math.Min(1800, count / 10) ? double.NaN : i % 65537 == 0 ? 4 : Math.Sin(i * .002) + .25 * Math.Sin(i * .071);
        waveform = new UniformWaveform(samples);
        Camera = new Camera1D(Origin + count * Delta / 2, 1);
    }
    internal void Initialize(double width, double height)
    {
        ObjectDisposedException.ThrowIf(disposed, this); Finite(width); Finite(height);
        if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width));
        Camera = new Camera1D(Camera.Center, width / (samples.Length * Delta));
        CursorPixel = width / 2; Resize(width, height);
    }
    internal void Resize(double width, double height)
    {
        ObjectDisposedException.ThrowIf(disposed, this); Finite(width); Finite(height);
        if (width < 1 || height < 1) return;
        ViewWidth = width; ViewHeight = height; Dirty(true);
    }
    internal void Pan(double pixels) { ObjectDisposedException.ThrowIf(disposed, this); Finite(pixels); Camera = Camera.Apply(new PanCommand(pixels)); Commands++; Dirty(true); }
    internal void Zoom(int direction)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (direction == 0) return;
        var factor = direction > 0 ? 1.25 : .8;
        if (Camera.PixelsPerUnit * factor is < .0001 or > 100000) return;
        Camera = Camera.Apply(new ZoomCommand(CursorPixel, factor), ViewWidth); Commands++; Dirty(true);
    }
    internal void Cursor(double pixel) { ObjectDisposedException.ThrowIf(disposed, this); Finite(pixel); CursorPixel = Math.Clamp(pixel, 0, ViewWidth); Commands++; Dirty(false); }
    internal double CursorWorld => Camera.Apply(new CursorCommand(CursorPixel), ViewWidth);
    internal void PinReference() { ObjectDisposedException.ThrowIf(disposed, this); ReferenceWorld = Camera.Apply(new CursorCommand(CursorPixel), ViewWidth); Commands++; Dirty(false); }
    internal void VerifyDataQueries()
    {
        Span<EnvelopeBucket> check = stackalloc EnvelopeBucket[1];
        waveform.WriteEnvelope(0, samples.Length, check);
        if (check[0].UnknownCount < 1 || !double.IsFinite(check[0].Minimum) || !double.IsFinite(check[0].Maximum))
            throw new InvalidOperationException("Synthetic full-range query lost known/unknown data");
        waveform.WriteEnvelope(0, Math.Min(100, samples.Length), check);
        if (check[0].UnknownCount != 100 || !double.IsNaN(check[0].Minimum))
            throw new InvalidOperationException("Unknown gap was replaced by a value");
    }
    internal int LowerBoundSample(double worldTime)
    {
        if (!double.IsFinite(worldTime)) throw new ArgumentOutOfRangeException(nameof(worldTime));
        // Search represented timestamps directly. Dividing an epoch-relative difference by Delta can
        // round across an integer sample boundary and pull an out-of-view spike into an edge bin.
        var lower = 0; var upper = samples.Length;
        while (lower < upper)
        {
            var middle = lower + (upper - lower) / 2;
            if (Origin + middle * Delta < worldTime) lower = middle + 1; else upper = middle;
        }
        return lower;
    }
    /// <summary>Publishes at most one latest camera generation; saturation preserves the complete old frame.</summary>
    internal bool TryPrepareFrame()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!dataDirty && !overlayDirty) return true;
        if (dataDirty)
        {
            var slot = pool.TryAcquire();
            if (slot is null) return false;
            try { BuildData(slot); }
            catch { slot.Release(); throw; }
            var old = published; published = slot; PublishedCamera = Camera;
            dataDirty = false; DataRevision++;
            old?.Release();
        }
        BuildOverlays(); overlayDirty = false; OverlayRevision++; Revision++; Changed?.Invoke();
        return true;
    }
    private void BuildData(WaveformGeometryPool.Slot slot)
    {
        var left = Camera.ScreenToWorld(0, ViewWidth); var right = Camera.ScreenToWorld(ViewWidth, ViewWidth);
        var start = LowerBoundSample(left); var end = LowerBoundSample(right);
        if (end > start) EnvelopeQueries++;
        var count = end > start ? waveform.WriteEnvelope(start, end, buckets.AsSpan(0, Math.Min(8192, Math.Max(1, (int)Math.Ceiling(ViewWidth)))) ) : 0;
        slot.Count = 0; unknown = 0; bins = count;
        for (var i = 0; i < count; i++)
        {
            var b = buckets[i]; unknown += b.UnknownCount;
            if (double.IsNaN(b.Minimum)) continue;
            // Mixed known/unknown bins retain their known extrema, but never connect to neighbouring bins.
            var x = Math.Clamp(Camera.WorldToScreen(Origin + b.Start * Delta, ViewWidth), 0, Math.Max(0, ViewWidth - 1));
            var x2 = Math.Clamp(Camera.WorldToScreen(Origin + b.EndExclusive * Delta, ViewWidth), 0, ViewWidth);
            // Fixed engineering amplitude axis [-5,+5], independent of missing data and zoom.
            var y = (5 - b.Maximum) / 10; var bottom = (5 - b.Minimum) / 10;
            slot.Writable[slot.Count++] = new((float)(x / ViewWidth), (float)y,
                (float)Math.Max(1 / ViewWidth, (x2 - x) / ViewWidth), (float)Math.Max(1 / ViewHeight, bottom - y));
        }
    }
    private void BuildOverlays()
    {
        var left = Camera.ScreenToWorld(0, ViewWidth); var right = Camera.ScreenToWorld(ViewWidth, ViewWidth);
        overlayCount = 0;
        overlays[overlayCount++] = new((float)(Math.Min(CursorPixel, ViewWidth - 1) / ViewWidth), 0, (float)(1 / ViewWidth), 1);
        var referencePixel = Camera.WorldToScreen(ReferenceWorld, ViewWidth);
        if (referencePixel >= 0 && referencePixel < ViewWidth)
            overlays[overlayCount++] = new((float)(referencePixel / ViewWidth), 0, (float)(2 / ViewWidth), 1);
        var index = (long)Math.Round((CursorWorld - Origin) / Delta);
        var value = index < 0 || index >= samples.Length ? "outside data" : double.IsNaN(samples[index]) ? "unknown (NaN)" : samples[index].ToString("F5", System.Globalization.CultureInfo.InvariantCulture);
        rectangleCount = DataGeometry.Length + overlayCount;
        status = FormattableString.Invariant($"t=[{left:F6}, {right:F6}] s | cursor={CursorWorld:F6} s, y={value} | ref={ReferenceWorld:F6} s, delta_t={MeasurementDelta:F6} s | bins={bins}, unknown={unknown}\nDrag to pan · wheel at cursor to zoom · amplitude [-5,+5] · {samples.Length:N0} samples · {WaveformDemo.Gpu switch { true => "native child WebGPU", false => "Skia" }} decision experiment");

    }
    /// <summary>Retires producer ownership; borrowed compositor generations remain valid until released.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; pool.Dispose(); published?.Release(); published = null;
    }
}
