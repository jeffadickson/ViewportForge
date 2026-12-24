// Adapted from the repository MIT-licensed SurfaceProbe NativeCompletion; preserves late-result ownership.
using System.Runtime.InteropServices;
using WebGpuSharp.FFI;
namespace ViewportForge.WebGPU;

/// <summary>Native handle kinds whose callback result requires cleanup if nobody consumes it.</summary>
internal enum NativeResultKind { None, Adapter, Device }

/// <summary>
/// Stable userdata with distinct callback/owner references. The owner is sequential;
/// callbacks may finish on another thread, including after the owner is disposed.
/// </summary>
internal sealed unsafe class NativeCompletion : IDisposable
{
    private struct State
    {
        internal int References, Completed, Status;
        internal nint Result;
        internal NativeResultKind Kind;
    }
    private State* state;
    private bool pending;
    private static int liveStates;
    internal bool HasPending => state is not null && pending;
    internal bool HasUnconsumedResult => state is not null && Volatile.Read(ref state->Completed) != 0 && state->Result != 0;
    private static int releasedUnconsumed;
    internal static int ReleasedUnconsumedHandles => Volatile.Read(ref releasedUnconsumed);
    internal static int LiveStates => Volatile.Read(ref liveStates);

    internal NativeCompletion()
    {
        state = (State*)NativeMemory.AllocZeroed((nuint)sizeof(State));
        state->References = 1;
        Interlocked.Increment(ref liveStates);
    }
    /// <summary>Reserves exactly one callback reference before passing userdata to native code.</summary>
    internal void* Begin(NativeResultKind kind = NativeResultKind.None)
    {
        ObjectDisposedException.ThrowIf(state is null, this);
        if (pending) throw new InvalidOperationException("A native callback is already pending");
        pending = true; state->Completed = 0; state->Status = 0; state->Result = 0; state->Kind = kind;
        Interlocked.Increment(ref state->References);
        return state;
    }
    /// <summary>Publishes a native result, then relinquishes the callback's reference exactly once.</summary>
    internal static void Complete(void* userdata, int status, nuint result = 0)
    {
        if (userdata is null) throw new ArgumentNullException(nameof(userdata));
        var value = (State*)userdata;
        value->Result = (nint)result; value->Status = status;
        Volatile.Write(ref value->Completed, 1);
        Release(value);
    }
    internal int Take()
    {
        ObjectDisposedException.ThrowIf(state is null, this);
        if (state->Kind != NativeResultKind.None) throw new InvalidOperationException("Handle result requires explicit transfer");
        return Take(out _);
    }
    /// <summary>Transfers ownership of a completed native result to the caller.</summary>
    internal int Take(out nuint result)
    {
        ObjectDisposedException.ThrowIf(state is null, this);
        if (!pending || Volatile.Read(ref state->Completed) == 0) throw new InvalidOperationException("No completed callback result");
        pending = false;
        result = (nuint)Interlocked.Exchange(ref state->Result, 0);
        return state->Status;
    }
    public void Dispose()
    {
        var owned = state;
        if (owned is null) return;
        state = null;
        Release(owned);
    }
    private static void Release(State* value)
    {
        if (Interlocked.Decrement(ref value->References) != 0) return;
        // Unconsumed late adapter/device results still carry their creation reference.
        var result = (nuint)value->Result;
        if (result != 0)
        {
            if (value->Kind == NativeResultKind.Adapter) { new AdapterHandle(result).Release(); Interlocked.Increment(ref releasedUnconsumed); }
            else if (value->Kind == NativeResultKind.Device) { new DeviceHandle(result).Release(); Interlocked.Increment(ref releasedUnconsumed); }
        }
        NativeMemory.Free(value);
        Interlocked.Decrement(ref liveStates);
    }
}
