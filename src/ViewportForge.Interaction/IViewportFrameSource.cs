using ViewportForge.Core;
namespace ViewportForge.Interaction;

/// <summary>Owner-thread command and physical-frame boundary shared by engineering domains.
/// Implementations generate contiguous primitives without per-primitive interface dispatch.</summary>
public interface IViewportFrameSource
{
    /// <summary>Physical framebuffer width, bounded to 8192.</summary>
    int Width { get; }
    /// <summary>Physical framebuffer height, bounded to 8192.</summary>
    int Height { get; }
    /// <summary>Changes whenever the next complete physical frame changes.</summary>
    ulong Revision { get; }
    /// <summary>Executes a validated domain operation; expected failures preserve valid state.</summary>
    ViewportOutcome Execute(ViewportCommand command);
    /// <summary>Writes a complete frame, or returns false/count zero without touching output.</summary>
    bool TryWritePrimitives(Span<Primitive> output, out int count);
}
