# ADR-0007: Public offscreen rendering foundation

Status: Accepted for the bounded M2 offscreen foundation, 2026-12-04.

Keep Core independent of UI and graphics packages. Rendering defines coarse frame-boundary
interfaces; primitive records are contiguous unmanaged 64-byte values. WebGPU is the
instanced backend, Skia the native CPU baseline, and Reference the deterministic analytic
renderer. Experimental Avalonia hosts and composition remain separate; these libraries
do not acquire an Avalonia dependency or imply a finalized production presentation path.

Reuse the existing pinned WebGPUSharp 0.5.8 raw Dawn API and ownership technique. Do not
wrap SurfaceProbe's process-global gate or managed finalizer-owned wrappers. Each device
has its own native callbacks and a three-region persistent instance buffer. Completion
callbacks gate reuse. Full capacity returns Busy; resize waits for retirement rather
than destroying active resources. Terminal loss requires a new backend instance while
caller-owned engineering geometry survives. No normal framebuffer readback occurs.

Primitive inputs are physical framebuffer pixels, already rebased from double world
coordinates. Per-instance clipping and source-over drawing preserve insertion order.
Rectangles, circles and round-capped thick segments establish the foundational batch;
points and polylines compose these. Analytic one-pixel coverage avoids dependence on
native GPU line support. Advanced CAD geometry, text/atlases and selection are later
milestones. Wire-format range and error conventions are part of the public contract.

Use existing SkiaSharp 2.88.9 and matching SkiaSharp.NativeAssets.Linux 2.88.9 explicitly
in the standalone backend graph. Avalonia's transitive native dependency cannot be
assumed by a Core consumer. The existing Linux package is preferred over introducing
a different no-Fontconfig variant; standard native dependencies must be documented and
verified. See the [official package](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Linux/2.88.9).
Skia's raster edge coverage is a baseline, not the analytic reference specification.

Alternative: extract and ship the whole experiment, preserving single-context globals,
fixed workloads and UI references. Rejected because it does not meet reusable ownership
or dependency boundaries. Alternative: introduce a larger scene/game/UI engine. Rejected
because existing raw graphics APIs, BCL memory and the narrow engineering command batch
satisfy the foundation without a new framework dependency. The M0 survey and weighted
matrix remain applicable; this decision does not select a final compositor bridge.

Qualification must exercise the public PrimitiveGallery entry point, independent pixel
oracles, malformed/property cases, actual GPU completion/loss, multiple backend instances,
Linux software Vulkan, Native AOT and allocation/coverage/mutation measurements. Five
independent simulated review perspectives inform the correction pass. Hardware-matrix,
native-memory reclamation, presentation latency and 120 Hz remain separate M7 gates.

Primary API semantics: [WebGPU specification](https://www.w3.org/TR/webgpu/),
[native asynchronous operations](https://webgpu-native.github.io/webgpu-headers/Asynchronous-Operations.html).
Runtime/native binary provenance remains in docs/research/runtime-assets.json and
dawn-shared-bridge.json. Release packaging still requires complete upstream notices.
