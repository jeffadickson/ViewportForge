# ADR-0004: Exit bounded M1 with explicit composition limits

Status: Accepted for experimental M1 scope, 2026-12-03; production host choice provisional.

The original M1 requires three executable equivalent-workload experiments, measurable
performance/allocation boundaries, resize, DPI, input, cleanup and portability evidence.
These are separate from proving a production imported-image path. The extended roadmap
also listed deeper integration qualification; unfinished items remain explicit backlog.

Keep the executable Avalonia/Skia baseline, raw WebGPU native child and standalone raw
WebGPU trials. Both procedural and persistent irregular rectangles use equivalent geometry;
normal rendering never reads pixels to the CPU. Windows hardware and Linux software
execution plus AOT support the bounded feasibility conclusion. Record software acceptance
separately and do not count it as Linux hardware qualification.

Do not select the pinned stack as a zero-copy compositor solution. The actual Windows
compositor advertises D3D11 image handles/keyed mutex and no semaphore types. Pinned
Avalonia source makes a GPU snapshot copy for imported images; WebGPUSharp0.5.8 lacks
the required Dawn producer bridge and adapter-LUID extensions. An API capability query
cannot substitute for import/adapter/synchronization evidence. Retain the native-child
limitations: scene overlays/clipping, default-screen X11 visual assumptions and one raw
probe per process. Imported-image composition is unimplemented, not qualified by fallback.

Production API work must preserve the nine architecture boundaries and may not assume
zero-copy, 120Hz, under20ms latency, allocation-free UI frames, device recovery or arbitrary
engineering coordinates from these experiments. Live monitor transitions, native Wayland,
macOS, physical Linux and broader adapter matrices need further qualification. The matched
wgpu-native comparison and a correctly versioned native bridge remain prioritized research.

Evidence: verification/m1-results.md; research/m1-composition.md; weighted matrix;
VF-M1-SURFACE-001, VF-M1-UPLOAD-001, VF-M1-INTEROP-001. This accepts a bounded feasibility
exit, not broad production requirement closure. All production requirements remain Draft.
