using System.Numerics;
using System.Runtime.CompilerServices;
using ViewportForge.Core;

namespace ViewportForge.Interaction;

/// <summary>An immutable engineering rectangle in double world units; IDs are unique and nonnegative.</summary>
public readonly record struct WorldRectangle(int Id, double X, double Y, double Width, double Height);
/// <summary>Supported deterministic viewport operations.</summary>
public enum ViewportAction
{
    /// <summary>Translate content by a physical-pixel delta.</summary>
    Pan,
    /// <summary>Zoom by a positive factor at a physical-pixel anchor.</summary>
    Zoom,
    /// <summary>Select the topmost rectangle at a physical pixel.</summary>
    Select,
    /// <summary>Restore the initial camera and clear selection.</summary>
    Reset,
    /// <summary>Restore the preceding camera/selection state.</summary>
    Undo,
    /// <summary>Restore the next camera/selection state.</summary>
    Redo,
    /// <summary>Set integer physical dimensions from zero through 8192; not undoable.</summary>
    Resize,
    /// <summary>Fit a physical box preserving aspect.</summary>
    BoxZoom,
    /// <summary>Select half-open box intersections.</summary>
    BoxSelect,
    /// <summary>Toggle topmost hit.</summary>
    ToggleSelect,
    /// <summary>Move physical crosshair.</summary>
    MoveCursor,
    /// <summary>Snap to visible corners within twelve pixels.</summary>
    SnapCursor,
    /// <summary>Hide crosshair.</summary>
    ClearCursor
}
/// <summary>Typed command shared by interactive and automated adapters.</summary>
/// <param name="Action">Operation to execute; original ordinal values remain stable.</param>
/// <param name="Position">Physical pixels, or integer framebuffer dimensions for resize.</param>
/// <param name="Value">Positive zoom factor for Zoom; ignored by other operations.</param>
/// <param name="End">Opposite physical box corner for BoxZoom or BoxSelect; required for those operations.</param>
public readonly record struct ViewportCommand(ViewportAction Action, WorldPoint Position, double Value = 0, WorldPoint? End = null);
/// <summary>Expected command result; failures do not change state or history.</summary>
public enum ViewportOutcome
{
    /// <summary>Command accepted.</summary>
    Success,
    /// <summary>Parameters or resulting camera are invalid.</summary>
    InvalidInput,
    /// <summary>No undo/redo state is available.</summary>
    HistoryEmpty,
    /// <summary>A bounded resource could not accept more data.</summary>
    CapacityExceeded
}
/// <summary>Stable identifier and human description shared by command adapters.</summary>
public readonly record struct ViewportCommandMetadata(ViewportAction Action, string Identifier, string Description);

/// <summary>Single-owner interaction over a copied, bounded scene. Call mutable operations on the creating thread.</summary>
public sealed class ViewportController : IViewportFrameSource
{
    private readonly WorldRectangle[] items;
    private readonly Camera2D initialCamera;
    private readonly int owner = Environment.CurrentManagedThreadId;
    private readonly State[] undo = new State[32], redo = new State[32];
    private int undoCount, redoCount;
    [InlineArray(64)]
    private struct SelectionBits { private ulong first; }
    private struct State(Camera2D camera, int selection)
    {
        public Camera2D Camera = camera;
        public int Selection = selection;
        public SelectionBits Bits;
    }
    private State current;
    private static readonly ViewportCommandMetadata[] metadata =
    [new(ViewportAction.Pan,"viewport.pan","Pan by physical pixels"),
  new(ViewportAction.Zoom,"viewport.zoom","Zoom at a physical-pixel anchor"),
  new(ViewportAction.Select,"viewport.select","Select the topmost rectangle"),
  new(ViewportAction.Reset,"viewport.reset","Restore initial camera and clear selection"),
  new(ViewportAction.Undo,"viewport.undo","Undo camera or selection"),
  new(ViewportAction.Redo,"viewport.redo","Redo camera or selection"),
  new(ViewportAction.Resize,"viewport.resize","Set physical framebuffer dimensions"),
  new(ViewportAction.BoxZoom,"viewport.boxZoom","Fit a physical box"),
  new(ViewportAction.BoxSelect,"viewport.boxSelect","Select box intersections"),
  new(ViewportAction.ToggleSelect,"viewport.toggleSelect","Toggle topmost hit"),
  new(ViewportAction.MoveCursor,"viewport.moveCursor","Move crosshair"),
  new(ViewportAction.SnapCursor,"viewport.snapCursor","Snap crosshair"),
  new(ViewportAction.ClearCursor,"viewport.clearCursor","Hide crosshair")];
    /// <summary>Creates a controller over at most 4096 rectangles, copied once. Invalid IDs, bounds or initial cameras throw.</summary>
    public ViewportController(ReadOnlySpan<WorldRectangle> items, Camera2D initialCamera)
    {
        if (items.Length > 4096) throw new ArgumentOutOfRangeException(nameof(items));
        if (!Safe(initialCamera, Width, Height)) throw new ArgumentOutOfRangeException(nameof(initialCamera));
        var ids = new HashSet<int>();
        foreach (var r in items)
            if (r.Id < 0 || !ids.Add(r.Id) || !double.IsFinite(r.X) || !double.IsFinite(r.Y)
             || !double.IsFinite(r.Width) || !double.IsFinite(r.Height) || r.Width < 0 || r.Height < 0
             || !double.IsFinite(r.X + r.Width) || !double.IsFinite(r.Y + r.Height)) throw new ArgumentException("Scene requires unique nonnegative IDs and finite nonnegative bounds.", nameof(items));
        this.items = items.ToArray(); this.initialCamera = initialCamera; Camera = initialCamera; current = new(initialCamera, -1);
    }
    /// <summary>Current camera in double world coordinates; read on the owner thread.</summary>
    public Camera2D Camera { get; private set; }
    /// <summary>Selected rectangle ID, or -1.</summary>
    public int SelectedId { get; private set; } = -1;
    /// <summary>Number of selected rectangles.</summary>
    public int SelectedCount { get { EnsureOwner(); var n = 0; for (int i = 0; i < 64; i++) n += BitOperations.PopCount(current.Bits[i]); return n; } }
    /// <summary>Physical crosshair location.</summary>
    public WorldPoint CursorPosition { get; private set; }
    /// <summary>Whether the crosshair is enabled.</summary>
    public bool CursorVisible { get; private set; }
    /// <summary>Copies all IDs in scene order, or leaves the destination untouched.</summary>
    public bool TryCopySelectedIds(Span<int> destination, out int count)
    {
        EnsureOwner(); count = 0;
        if (destination.Length < SelectedCount) return false;
        for (int i = 0; i < items.Length; i++) if (IsSelected(current, i)) destination[count++] = items[i].Id;
        return true;
    }
    /// <summary>Revision incremented once per accepted state change, including undo/redo and resize.</summary>
    public ulong Revision { get; private set; }
    /// <summary>Physical framebuffer width, initially 1280.</summary>
    public int Width { get; private set; } = 1280;
    /// <summary>Physical framebuffer height, initially 720.</summary>
    public int Height { get; private set; } = 720;
    /// <summary>Stable discoverable command metadata; no UI framework dependencies.</summary>
    public static ReadOnlySpan<ViewportCommandMetadata> Commands => metadata;
    /// <summary>Executes atomically on the creating thread. Resize and cursor changes are not recorded in history; no-op success leaves history and revision intact.</summary>
    public ViewportOutcome Execute(ViewportCommand command)
    {
        EnsureOwner();
        var next = current;
        switch (command.Action)
        {
            case ViewportAction.Resize:
                var size = command.Position;
                if (!Finite(size) || size.X < 0 || size.Y < 0 || size.X > 8192 || size.Y > 8192 || size.X != Math.Truncate(size.X) || size.Y != Math.Truncate(size.Y)
                 || !Safe(Camera, (int)size.X, (int)size.Y)) return ViewportOutcome.InvalidInput;
                if (Width != (int)size.X || Height != (int)size.Y) { Width = (int)size.X; Height = (int)size.Y; Revision++; }
                return ViewportOutcome.Success;
            case ViewportAction.Undo:
                if (undoCount == 0) return ViewportOutcome.HistoryEmpty;
                next = undo[undoCount - 1]; if (!Safe(next.Camera, Width, Height)) return ViewportOutcome.InvalidInput;
                Push(redo, ref redoCount, current); undoCount--; Apply(next); return ViewportOutcome.Success;
            case ViewportAction.Redo:
                if (redoCount == 0) return ViewportOutcome.HistoryEmpty;
                next = redo[redoCount - 1]; if (!Safe(next.Camera, Width, Height)) return ViewportOutcome.InvalidInput;
                Push(undo, ref undoCount, current); redoCount--; Apply(next); return ViewportOutcome.Success;
            case ViewportAction.Reset: next = new(initialCamera, -1); break;
            case ViewportAction.Select:
                if (!Finite(command.Position)) return ViewportOutcome.InvalidInput;
                next.Bits = default; next.Selection = HitTest(command.Position);
                for (int i = 0; i < items.Length; i++) if (items[i].Id == next.Selection) SetSelected(ref next, i, true);
                break;
            case ViewportAction.ToggleSelect:
                if (!Finite(command.Position)) return ViewportOutcome.InvalidInput;
                var hit = HitTest(command.Position);
                for (int i = 0; i < items.Length; i++) if (items[i].Id == hit) SetSelected(ref next, i, !IsSelected(next, i));
                next.Selection = -1;
                for (int i = 0; i < items.Length; i++) if (IsSelected(next, i)) next.Selection = items[i].Id;
                break;
            case ViewportAction.BoxZoom:
            case ViewportAction.BoxSelect:
                if (!TryBox(command, ref next)) return ViewportOutcome.InvalidInput;
                break;
            case ViewportAction.ClearCursor:
                if (CursorVisible) { CursorVisible = false; Revision++; }
                return ViewportOutcome.Success;
            case ViewportAction.MoveCursor:
            case ViewportAction.SnapCursor:
                if (!Finite(command.Position)) return ViewportOutcome.InvalidInput;
                var cursor = command.Action == ViewportAction.SnapCursor ? Snap(command.Position) : command.Position;
                if (!CursorVisible || CursorPosition != cursor) { CursorPosition = cursor; CursorVisible = true; Revision++; }
                return ViewportOutcome.Success;
            case ViewportAction.Pan:
            case ViewportAction.Zoom:
                if (!Finite(command.Position) || command.Action == ViewportAction.Zoom && (!double.IsFinite(command.Value) || command.Value <= 0)) return ViewportOutcome.InvalidInput;
                try { next = next with { Camera = command.Action == ViewportAction.Pan ? Camera.Pan(command.Position) : Camera.ZoomAt(command.Position, command.Value) }; }
                catch (ArgumentOutOfRangeException) { return ViewportOutcome.InvalidInput; }
                break;
            default: return ViewportOutcome.InvalidInput;
        }
        if (!Safe(next.Camera, Width, Height)) return ViewportOutcome.InvalidInput;
        if (Same(next, current)) return ViewportOutcome.Success;
        Push(undo, ref undoCount, current); redoCount = 0; Apply(next); return ViewportOutcome.Success;
    }
    /// <summary>Returns the last-painted rectangle containing the pixel, using half-open world and viewport bounds.</summary>
    public int HitTest(WorldPoint pixel)
    {
        EnsureOwner();
        if (!Finite(pixel) || pixel.X < 0 || pixel.Y < 0 || pixel.X >= Width || pixel.Y >= Height) return -1;
        var p = Camera.Unproject(pixel);
        for (var i = items.Length - 1; i >= 0; i--) { var r = items[i]; if (p.X >= r.X && p.Y >= r.Y && p.X < r.X + r.Width && p.Y < r.Y + r.Height) return r.Id; }
        return -1;
    }
    /// <summary>Writes a complete bounded physical frame. Capacity failure returns false, count zero, and leaves destination unchanged.</summary>
    public bool TryWritePrimitives(Span<Primitive> destination, out int count)
    {
        EnsureOwner(); count = 0;
        // Count first: a failed request must never expose a partially prepared frame.
        var required = Write(default, false); if (required > destination.Length) return false;
        count = Write(destination, true); return true;
    }
    private int Write(Span<Primitive> target, bool write)
    {
        if (Width == 0 || Height == 0) return 0;
        var count = 0; var clip = new Vector4(0, 0, Width, Height);
        var spacing = GridSpacing();
        if (double.IsFinite(spacing) && spacing > 0)
        {
            var step = spacing * Camera.Scale;
            if (double.IsFinite(step) && step >= 32)
            {
                // Remainder avoids overflowing origin/spacing at very large origins.
                var x = -(Camera.Origin.X % spacing) * Camera.Scale; if (x < 0) x += step;
                for (var n = 0; n < 258 && x < Width; n++, x += step) Add(target, write, ref count, Primitive.Line((float)x, 0, (float)x, Height, 1, new(.13f, .16f, .2f, 1), clip));
                var y = -(Camera.Origin.Y % spacing) * Camera.Scale; if (y < 0) y += step;
                for (var n = 0; n < 258 && y < Height; n++, y += step) Add(target, write, ref count, Primitive.Line(0, (float)y, Width, (float)y, 1, new(.13f, .16f, .2f, 1), clip));
            }
        }
        var axisX = -Camera.Origin.X * Camera.Scale; var axisY = -Camera.Origin.Y * Camera.Scale;
        if (axisX >= 0 && axisX <= Width) Add(target, write, ref count, Primitive.Line((float)axisX, 0, (float)axisX, Height, 2, new(.45f, .25f, .25f, 1), clip));
        if (axisY >= 0 && axisY <= Height) Add(target, write, ref count, Primitive.Line(0, (float)axisY, Width, (float)axisY, 2, new(.25f, .45f, .25f, 1), clip));
        foreach (var r in items)
        {
            if (!Bounds(r, out var x0, out var y0, out var x1, out var y1)) continue;
            Add(target, write, ref count, Primitive.Rectangle((float)x0, (float)y0, (float)(x1 - x0), (float)(y1 - y0), new(.2f, .55f, .8f, 1), clip));
        }
        // Draw the selection after the scene so subsequent rectangles cannot hide it.
        for (var itemIndex = 0; itemIndex < items.Length; itemIndex++)
        {
            if (!IsSelected(current, itemIndex)) continue;
            var r = items[itemIndex];
            // Expand original edges by the one-pixel half stroke before clipping. Expanding
            // clipped fill bounds would invent selection edges along the viewport boundary.
            // Rectangle strips give a square-corner two-pixel outline and also represent
            // partially visible strokes whose center lies beyond the 8192 coordinate limit.
            var x0 = (r.X - Camera.Origin.X) * Camera.Scale;
            var y0 = (r.Y - Camera.Origin.Y) * Camera.Scale;
            var x1 = (r.X + r.Width - Camera.Origin.X) * Camera.Scale;
            var y1 = (r.Y + r.Height - Camera.Origin.Y) * Camera.Scale;
            SelectionEdge(target, write, ref count, x0 - 1, y0 - 1, x1 + 1, y0 + 1, clip);
            SelectionEdge(target, write, ref count, x1 - 1, y0 - 1, x1 + 1, y1 + 1, clip);
            SelectionEdge(target, write, ref count, x0 - 1, y1 - 1, x1 + 1, y1 + 1, clip);
            SelectionEdge(target, write, ref count, x0 - 1, y0 - 1, x0 + 1, y1 + 1, clip);
        }
        if (CursorVisible && CursorPosition.X >= 0 && CursorPosition.X < Width && CursorPosition.Y >= 0 && CursorPosition.Y < Height)
        {
            Add(target, write, ref count, Primitive.Line((float)CursorPosition.X, 0, (float)CursorPosition.X, Height, 1, Vector4.One, clip));
            Add(target, write, ref count, Primitive.Line(0, (float)CursorPosition.Y, Width, (float)CursorPosition.Y, 1, Vector4.One, clip));
        }
        return count;
    }
    private void SelectionEdge(Span<Primitive> target, bool write, ref int count,
        double x0, double y0, double x1, double y1, Vector4 clip)
    {
        // Overflow to signed infinity is harmless here: intersect each original strip
        // with finite physical bounds in double before converting the surviving result.
        x0 = Math.Max(0, x0); y0 = Math.Max(0, y0);
        x1 = Math.Min(Width, x1); y1 = Math.Min(Height, y1);
        if (x1 <= x0 || y1 <= y0) return;
        Add(target, write, ref count, Primitive.Rectangle((float)x0, (float)y0,
            (float)(x1 - x0), (float)(y1 - y0), new(1, .75f, .15f, 1), clip));
    }
    private bool Bounds(WorldRectangle r, out double x0, out double y0, out double x1, out double y1)
    {
        // Subtract first, clip in double relative world space, then scale and convert.
        var maxX = Width / Camera.Scale; var maxY = Height / Camera.Scale;
        x0 = Math.Max(0, r.X - Camera.Origin.X); y0 = Math.Max(0, r.Y - Camera.Origin.Y);
        x1 = Math.Min(maxX, r.X + r.Width - Camera.Origin.X); y1 = Math.Min(maxY, r.Y + r.Height - Camera.Origin.Y);
        if (x1 <= x0 || y1 <= y0) return false;
        x0 = Math.Clamp(x0 * Camera.Scale, 0, Width); x1 = Math.Clamp(x1 * Camera.Scale, 0, Width);
        y0 = Math.Clamp(y0 * Camera.Scale, 0, Height); y1 = Math.Clamp(y1 * Camera.Scale, 0, Height); return x1 > x0 && y1 > y0;
    }
    private double GridSpacing()
    {
        var desired = 64 / Camera.Scale; if (!double.IsFinite(desired) || desired <= 0) return double.NaN;
        var power = Math.Pow(10, Math.Floor(Math.Log10(desired))); var fraction = desired / power;
        return (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10) * power;
    }
    private static void Add(Span<Primitive> target, bool write, ref int count, Primitive p) { if (write) target[count] = p; count++; }
    private static bool Finite(WorldPoint p) => double.IsFinite(p.X) && double.IsFinite(p.Y);
    private static bool Safe(Camera2D c, int width, int height) => Finite(c.Origin) && double.IsFinite(c.Scale) && c.Scale > 0
     && double.IsFinite(width / c.Scale) && double.IsFinite(height / c.Scale)
     && double.IsFinite(c.Origin.X + width / c.Scale) && double.IsFinite(c.Origin.Y + height / c.Scale);
    private static void Push(State[] stack, ref int count, State state)
    {
        if (count == stack.Length) { Array.Copy(stack, 1, stack, 0, stack.Length - 1); count--; }
        stack[count++] = state;
    }
    private void Apply(State state) { current = state; Camera = state.Camera; SelectedId = state.Selection; Revision++; }
    private static bool IsSelected(in State state, int i) => (state.Bits[i / 64] & (1UL << (i % 64))) != 0;
    // Bits address copied scene indices, independent of arbitrary nonnegative public IDs.
    private static void SetSelected(ref State state, int i, bool value)
    {
        var mask = 1UL << (i % 64);
        if (value) state.Bits[i / 64] |= mask; else state.Bits[i / 64] &= ~mask;
    }
    private static bool Same(in State a, in State b)
    {
        if (a.Camera != b.Camera || a.Selection != b.Selection) return false;
        for (int i = 0; i < 64; i++) if (a.Bits[i] != b.Bits[i]) return false;
        return true;
    }
    private bool TryBox(ViewportCommand command, ref State next)
    {
        if (command.End is not { } end || !Finite(command.Position) || !Finite(end) || Width == 0 || Height == 0) return false;
        var left = Math.Min(command.Position.X, end.X); var top = Math.Min(command.Position.Y, end.Y);
        var right = Math.Max(command.Position.X, end.X); var bottom = Math.Max(command.Position.Y, end.Y);
        if (right <= left || bottom <= top) return false;
        var a = new WorldPoint(Camera.Origin.X + left / Camera.Scale, Camera.Origin.Y + top / Camera.Scale);
        var b = new WorldPoint(Camera.Origin.X + right / Camera.Scale, Camera.Origin.Y + bottom / Camera.Scale);
        if (!Finite(a) || !Finite(b) || b.X <= a.X || b.Y <= a.Y) return false;
        if (command.Action == ViewportAction.BoxSelect)
        {
            next.Bits = default; next.Selection = -1;
            for (int i = 0; i < items.Length; i++)
            {
                var r = items[i];
                if (r.Width > 0 && r.Height > 0 && r.X < b.X && r.X + r.Width > a.X && r.Y < b.Y && r.Y + r.Height > a.Y)
                { SetSelected(ref next, i, true); next.Selection = r.Id; }
            }
        }
        else
        {
            var scale = Math.Min(Width / (b.X - a.X), Height / (b.Y - a.Y));
            var origin = new WorldPoint(a.X - (Width / scale - (b.X - a.X)) / 2, a.Y - (Height / scale - (b.Y - a.Y)) / 2);
            if (!Finite(origin) || !double.IsFinite(scale) || scale <= 0) return false;
            next.Camera = new(origin, scale);
        }
        return true;
    }
    private WorldPoint Snap(WorldPoint pixel)
    {
        var best = pixel; var distance = 144d; var found = false;
        // Scene order, then TL/TR/BL/BR resolves equal distances deterministically.
        foreach (var r in items)
        {
            if (r.Width <= 0 || r.Height <= 0) continue;
            for (int corner = 0; corner < 4; corner++)
            {
                var x = ((corner % 2 == 0 ? r.X : r.X + r.Width) - Camera.Origin.X) * Camera.Scale;
                var y = ((corner < 2 ? r.Y : r.Y + r.Height) - Camera.Origin.Y) * Camera.Scale;
                if (x < 0 || y < 0 || x >= Width || y >= Height) continue;
                var dx = x - pixel.X; var dy = y - pixel.Y; var d = dx * dx + dy * dy;
                if (d <= 144 && (!found || d < distance)) { distance = d; best = new(x, y); found = true; }
            }
        }
        return best;
    }
    private void EnsureOwner() { if (Environment.CurrentManagedThreadId != owner) throw new InvalidOperationException("Viewport interaction requires its creating thread."); }
}
