using ViewportForge.Core;
using ViewportForge.Interaction;
namespace ViewportForge.Avalonia;

/// <summary>Three fixed managed geometry buffers with one UI producer and immutable retained readers.</summary>
public sealed class ViewportFramePool : IDisposable
{
    internal sealed class Slot { internal readonly Primitive[] Items = new Primitive[32768]; internal int References, Count; internal ulong Revision; internal double Scaling; }
    private readonly object gate = new();
    private readonly Slot[] slots = [new(), new(), new()];
    private Slot? published;
    private IViewportFrameSource? publishedController;
    private bool disposed;
    /// <summary>Raised outside the pool lock when a retained buffer becomes writable.</summary>
    public event Action? ResourcesAvailable;
    /// <summary>Number of slots with live producer or reader references.</summary>
    public int OutstandingBuffers { get { lock (gate) return slots.Count(s => s.References > 0); } }
    internal double? PublishedScaling { get { lock (gate) return published?.Scaling; } }
    internal ulong? PublishedRevision { get { lock (gate) return published?.Revision; } }
    /// <summary>Writes only a free slot, capturing scaling with geometry. Saturation or generation failure preserves the last complete frame.</summary>
    public bool TryPrepare(IViewportFrameSource controller, double scaling = 1)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!double.IsFinite(scaling) || scaling <= 0) throw new ArgumentOutOfRangeException(nameof(scaling));
            // Revision numbers are local to a controller, never a global scene identity.
            if (ReferenceEquals(publishedController, controller) && published?.Revision == controller.Revision && published.Scaling == scaling) return true;
            var slot = Array.Find(slots, s => s.References == 0); if (slot is null) return false;
            if (!controller.TryWritePrimitives(slot.Items, out int count)) return false;
            slot.Count = count; slot.Revision = controller.Revision; slot.Scaling = scaling; slot.References = 1;
            if (published is not null) published.References--;
            published = slot; publishedController = controller; return true;
        }
    }
    /// <summary>Preserves the rectangle-controller publication entry point.</summary>
    public bool TryPrepare(ViewportController controller, double scaling = 1) => TryPrepare((IViewportFrameSource)controller, scaling);
    /// <summary>Retains the last complete generation, or null before first publication.</summary>
    public Frame? Retain()
    {
        lock (gate) { if (disposed || published is null) return null; published.References++; return new Frame(this, published); }
    }
    private void Release(Slot slot)
    {
        bool available; lock (gate) available = --slot.References == 0 && !disposed;
        if (available) ResourcesAvailable?.Invoke();
    }
    /// <summary>Releases producer publication on visual detachment while preserving retained readers.</summary>
    public void ReleasePublication() { lock (gate) { if (published is not null) published.References--; published = null; publishedController = null; } }
    /// <summary>Retires producer ownership; existing readers remain valid until they release their generation.</summary>
    public void Dispose() { lock (gate) { if (disposed) return; disposed = true; if (published is not null) published.References--; published = null; publishedController = null; } }
    /// <summary>A retained immutable generation. Dispose exactly when its consumer finishes.</summary>
    public sealed class Frame : IDisposable
    {
        private ViewportFramePool? owner;
        private readonly Slot slot;
        internal Frame(ViewportFramePool owner, Slot slot) { this.owner = owner; this.slot = slot; }
        /// <summary>Borrowed physical-pixel geometry, valid until this lease is disposed.</summary>
        public ReadOnlySpan<Primitive> Primitives { get { ObjectDisposedException.ThrowIf(owner is null, this); return slot.Items.AsSpan(0, slot.Count); } }
        /// <summary>Controller revision published with this complete frame.</summary>
        public ulong Revision => slot.Revision;
        /// <summary>DIP-to-physical scaling captured atomically with this geometry generation.</summary>
        public double Scaling => slot.Scaling;
        /// <summary>Releases the retained reader; repeated disposal is harmless.</summary>
        public void Dispose() => Interlocked.Exchange(ref owner, null)?.Release(slot);
    }
}
