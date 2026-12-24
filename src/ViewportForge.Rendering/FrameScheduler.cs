namespace ViewportForge.Rendering;

/// <summary>Bounded render-thread-owned reservations with completion-watermark retirement.</summary>
public sealed class FrameScheduler
{
    // Process-wide identity allocation carries no device or callback state; it prevents foreign tickets aliasing.
    private static long nextGeneration;
    private readonly int owner = Environment.CurrentManagedThreadId;
    private readonly FrameTicket[] tickets;
    private readonly byte[] states; // 0 free, 1 reserved, 2 submitted.
    private ulong serial;
    private bool lost;
    /// <summary>Creates a fixed-capacity scheduler; reservations consume capacity before submission.</summary>
    public FrameScheduler(int capacity = 3) { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity); tickets = new FrameTicket[capacity]; states = new byte[capacity]; Generation = NewGeneration(); }
    /// <summary>Unique scheduler/device-generation identity.</summary>
    public ulong Generation { get; private set; }
    /// <summary>Submitted frame count.</summary>
    public ulong Submitted { get; private set; }
    /// <summary>Retired successfully completed frame count.</summary>
    public ulong Completed { get; private set; }
    /// <summary>Reserved and submitted regions currently unavailable for reuse.</summary>
    public int InFlight { get; private set; }
    /// <summary>Maximum simultaneous reservations.</summary>
    public int Capacity => states.Length;
    /// <summary>Reserves a free region, returning Busy without allocating when saturated.</summary>
    public RenderStatus TryReserve(out FrameTicket ticket)
    {
        CheckThread(); ticket = default; if (lost) return RenderStatus.DeviceLost;
        for (int i=0;i<states.Length;i++) if(states[i]==0) { ticket=new(Generation, checked(++serial)); tickets[i]=ticket; states[i]=1; InFlight++; return RenderStatus.Success; }
        return RenderStatus.Busy;
    }
    /// <summary>Returns the backing region index for a live ticket, or -1 for an invalid ticket.</summary>
    public int GetSlot(FrameTicket ticket) { CheckThread(); return Find(ticket); }
    /// <summary>Transitions one reservation to submitted. Submit in serial order.</summary>
    public RenderStatus Submit(FrameTicket ticket)
    {
        CheckThread(); if(lost) return RenderStatus.DeviceLost; int i=Find(ticket); if(i<0 || states[i]!=1) return RenderStatus.InvalidInput;
        // A later submitted serial must never precede an older reservation: completion is a watermark.
        for(int j=0;j<states.Length;j++) if(states[j]==1 && tickets[j].Serial<ticket.Serial) return RenderStatus.InvalidInput;
        states[i]=2; Submitted++; return RenderStatus.Success;
    }
    /// <summary>Cancels an unsubmitted reservation only.</summary>
    public RenderStatus Cancel(FrameTicket ticket) { CheckThread(); if(lost)return RenderStatus.DeviceLost; int i=Find(ticket); if(i<0 || states[i]!=1)return RenderStatus.InvalidInput; states[i]=0; InFlight--; return RenderStatus.Success; }
    /// <summary>Retires submitted frames through an ordered queue-completion watermark.</summary>
    public RenderStatus Complete(FrameTicket ticket)
    {
        CheckThread(); if(lost)return RenderStatus.DeviceLost; int i=Find(ticket); if(i<0 || states[i]!=2)return RenderStatus.InvalidInput;
        for(int j=0;j<states.Length;j++) if(states[j]==2 && tickets[j].Serial<=ticket.Serial) {states[j]=0; InFlight--; Completed++;}
        return RenderStatus.Success;
    }
    /// <summary>Terminally invalidates all tickets after loss; this does not free native borrowers.</summary>
    public void Invalidate() { CheckThread(); lost=true; Generation=NewGeneration(); Array.Clear(states); InFlight=0; }
    private int Find(FrameTicket ticket) { if(ticket.Generation!=Generation || ticket.Serial==0)return -1; for(int i=0;i<states.Length;i++)if(states[i]!=0 && tickets[i]==ticket)return i; return -1; }
    private void CheckThread() { if(Environment.CurrentManagedThreadId!=owner)throw new InvalidOperationException("Scheduler must be used on its owning render thread."); }
    private static ulong NewGeneration() { long value=Interlocked.Increment(ref nextGeneration); if(value<=0)throw new InvalidOperationException("Generation identity space exhausted."); return (ulong)value; }
}
