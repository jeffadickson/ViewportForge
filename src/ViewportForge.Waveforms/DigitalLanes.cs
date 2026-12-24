using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;

namespace ViewportForge.Waveforms;

/// <summary>Half-open tick interval and optional absolute measurements for one shared camera.</summary>
public readonly record struct TimingWindow(long Start, Int128 Span, long? A = null, long? B = null);

public sealed partial class DigitalWaveformController
{
    /// <summary>Current exact camera state, independent of physical surface dimensions.</summary>
    public TimingWindow Window => new(state.Start, state.Span, state.A, state.B);

    /// <summary>Atomically restores one exact camera command. Measurements may be outside the view.</summary>
    public ViewportOutcome SetWindow(TimingWindow window)
    {
        Check();
        bool Valid(long? tick) => tick is null || tick >= Source.FirstTick && tick <= Source.LastTick;
        // Subtract before comparing so even Int128.MaxValue cannot overflow.
        if (window.Start < Source.FirstTick || window.Span < 1 ||
            window.Span > (Int128)Source.LastTick + 1 - window.Start || !Valid(window.A) || !Valid(window.B))
            return ViewportOutcome.InvalidInput;
        if (window != Window)
        {
            Push(undo,ref undoCount,state);
            redoCount=0;
            snappedTick=null;
            state=new(window.Start,window.Span,window.A,window.B);
            Revision++;
        }
        return ViewportOutcome.Success;
    }

    /// <summary>Reuses the camera scratch space for a borrowed lane with an identical time domain.
    /// Primitive budget selects a conservative number of dense bins. Rejection leaves output untouched.</summary>
    public bool TryWriteLane(DigitalEnvelopeIndex lane, Span<Primitive> output, out int written)
    {
        Check();
        ArgumentNullException.ThrowIfNull(lane);
        written=0;
        if (output.Length<12 || lane.Source.FirstTick!=Source.FirstTick || lane.Source.LastTick!=Source.LastTick)
            return false;
        var primary=Index;
        try
        {
            Index=lane;
            Prepare(output.Length);
            if(count>output.Length) return false;
            geometry.AsSpan(0,count).CopyTo(output);
            written=count;
            return true;
        }
        finally
        {
            // The lane geometry replaced the primary cache even on a partial failure.
            Index=primary;
            prepared=ulong.MaxValue;
        }
    }
}
