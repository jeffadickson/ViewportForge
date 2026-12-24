using System.Numerics;
using ViewportForge.Core;
namespace ViewportForge.Rendering;

/// <summary>Expected outcomes of a rendering boundary operation.</summary>
public enum RenderStatus
{
    /// <summary>The operation succeeded.</summary>
    Success,
    /// <summary>Resources remain in flight; retry after polling.</summary>
    Busy,
    /// <summary>The framebuffer has zero area.</summary>
    Suspended,
    /// <summary>The device is terminally lost and requires explicit recreation.</summary>
    DeviceLost,
    /// <summary>Input failed validation without changing published state.</summary>
    InvalidInput,
    /// <summary>The backend was disposed.</summary>
    Disposed
}
/// <summary>Opaque backend/device-incarnation identity and serial; resizing retains generation. Serials are not reusable region indices.</summary>
public readonly record struct FrameTicket(ulong Generation, ulong Serial);
/// <summary>Cumulative submission/completion counters and owned payload bytes (excluding opaque driver/runtime allocations). Disposed backends report zero owned payload and InFlight; disposal does not assert successful completion. No presentation timing is implied.</summary>
public readonly record struct RenderStatistics(ulong Submitted, ulong Completed, ulong DrawCalls, ulong UploadedBytes, int InFlight, ulong ResourceBytes, ulong Generation);
/// <summary>Render-thread-owned backend. Wrong-thread calls are programmer errors, including disposal.</summary>
public interface IRenderBackend : IDisposable
{
    /// <summary>Physical framebuffer width, at most 8192.</summary>
    int Width { get; }
    /// <summary>Physical framebuffer height, at most 8192.</summary>
    int Height { get; }
    /// <summary>Current counters; completed means GPU/software completion, never presentation.</summary>
    RenderStatistics Statistics { get; }
    /// <summary>Validates and copies a stable ordered batch before returning. An empty batch still clears.</summary>
    RenderStatus TryRender(ReadOnlySpan<Primitive> primitives, Vector4 clearColor, out FrameTicket ticket);
    /// <summary>Processes device completion/loss notifications without blocking.</summary>
    RenderStatus Poll();
    /// <summary>Waits at most the supplied timeout for completion, returning Busy on timeout. Only [zero, one minute] is valid; infinity is invalid. Zero polls once.</summary>
    RenderStatus WaitIdle(TimeSpan timeout);
    /// <summary>Replaces only retired targets; zero dimensions suspend, and live frames return Busy.</summary>
    RenderStatus TryResize(int width, int height);
}
