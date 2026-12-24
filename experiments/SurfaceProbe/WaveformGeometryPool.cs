using System.Buffers;

namespace ViewportForge.Experiments;

/// <summary>Three admitted buffers; pool cache limits alone do not bound outstanding rents.</summary>
internal sealed class WaveformGeometryPool : IDisposable
{
    private readonly ArrayPool<IrregularWorkload.Instance> pool = ArrayPool<IrregularWorkload.Instance>.Create(8192, 3);
    private readonly Slot[] slots = new Slot[3];
    private int outstanding;
    private int retired;
    internal Action? Available;
    internal int Outstanding => Volatile.Read(ref outstanding);
    internal WaveformGeometryPool()
    {
        try
        {
            for (var i = 0; i < slots.Length; i++) { slots[i] = new Slot(this, pool.Rent(8192)); outstanding++; }
        }
        catch { Dispose(); throw; }
    }
    // Acquisition and scene publication have one UI-thread producer. Consumers only release.
    internal Slot? TryAcquire()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref retired) != 0, this);
        foreach (var slot in slots) if (slot.TryAcquire()) return slot;
        return null;
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref retired, 1) != 0) return;
        foreach (var slot in slots) slot?.Retire();
    }
    internal sealed class Slot(WaveformGeometryPool owner, IrregularWorkload.Instance[] buffer)
    {
        private IrregularWorkload.Instance[]? array = buffer;
        private int references, retired;
        internal int Count;
        internal Span<IrregularWorkload.Instance> Writable => array.AsSpan(0, 8192);
        internal ReadOnlySpan<IrregularWorkload.Instance> Geometry => array.AsSpan(0, Count);
        internal bool TryAcquire() => Interlocked.CompareExchange(ref references, 1, 0) == 0;
        // Caller already owns a reference, so the buffer cannot retire during retention.
        internal void Retain() => Interlocked.Increment(ref references);
        internal void Release()
        {
            if (Interlocked.Decrement(ref references) != 0) return;
            if (Volatile.Read(ref retired) != 0) Return();
            else if (Volatile.Read(ref owner.retired) == 0) owner.Available?.Invoke();
        }
        internal void Retire()
        {
            Volatile.Write(ref retired, 1);
            if (Volatile.Read(ref references) == 0) Return();
        }
        private void Return()
        {
            var old = Interlocked.Exchange(ref array, null);
            if (old is null) return;
            owner.pool.Return(old); Interlocked.Decrement(ref owner.outstanding);
        }
    }
}
