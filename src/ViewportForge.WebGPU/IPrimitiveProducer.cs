using ViewportForge.Core;
using WebGpuSharp.FFI;

namespace ViewportForge.WebGPU;

/// <summary>Optional owner-thread producer for one submitted primitive range.
/// Encode into the borrowed encoder without submitting it. Populate every
/// instance in the range, including any ordinary CPU primitives. The return
/// value counts CPU bytes written for renderer statistics. All handles are borrowed.</summary>
public interface IPrimitiveProducer
{
    /// <summary>Writes a complete frame into a completion-gated vertex region.</summary>
    ulong Encode(DeviceHandle device,QueueHandle queue,CommandEncoderHandle encoder,
        BufferHandle vertices,ulong offset,ReadOnlySpan<Primitive> frame);
}

public sealed partial class WebGpuBackend
{
    /// <summary>Optional producer for subsequent frames. Caller owns its lifetime.</summary>
    public IPrimitiveProducer? PrimitiveProducer {get;set;}
}
