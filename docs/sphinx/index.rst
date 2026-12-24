ViewportForge engineering documentation
=======================================

The repository contains research/feasibility history and reusable bounded M2/M3
rendering, interaction, text and desktop adapters. M4 adds analog storage, exact
envelopes, bounded acquisition and a native waveform viewer. Read the latest
milestone verification record for acceptance; earlier continuation sections below
are historical. Production release and broad M7 qualification remain outstanding.

M5 adds integer-time digital sources, four-state buses and a native timing viewer.
See ``docs/verification/m5-large-data-results.md`` and the integration review for
executed scope. Data query timing is not display timing.

Local text performance qualification now compares WebGPU, Skia image adapters and
cached native Skia text on the same Intel UHD630. See the repository performance/
text-qualification.md and verification/text-performance-results.md for measured
distributions, allocation scopes, source provenance and remaining display limits.

System boundaries
-----------------

Engineering storage, visibility/LOD, double/integer coordinate transforms,
command generation, GPU resource ownership, backend rendering, host integration,
interaction and text are separate concerns. The future Core shall not depend on
Avalonia. The current SurfaceProbe intentionally combines them only to expose
integration risks before freezing production APIs.

Evidence and scope
------------------

The Markdown research survey, decision matrix, ADRs, requirements traceability,
review dispositions and verification evidence are authoritative repository records.
StrictDoc parses the .sdoc requirement baseline; statuses are scoped per milestone
and statement. Original broad requirements retain their own outstanding gates.
CPU CI does not qualify a GPU. The physical-GPU CLI check is opt-in and rejects
software/unknown adapter types. Readback is confined to verification mode.

Open gates
----------

* Deterministic raw-handle ownership and exception-safe construction/shutdown.
* Native texture/semaphore interoperability with the Avalonia compositor.
* Windows/Linux platform, DPI, input and multi-window qualification.
* Representative uploaded data and resource/allocation measurements.
* Exact engineering precision, text and waveform semantics.

Public reusable APIs live under src and emit C# XML documentation. A standalone
rendered API reference site remains a documentation follow-up.
Raw offscreen ownership continuation
-----------------------------------

A separate raw WebGPU path now owns creation references directly and retains stable
callback userdata across owner disposal. Opt-in native tests cover abandoned results,
reference pixels and repeated lifecycle operation on Windows hardware and Linux
software Vulkan. This does not qualify the existing managed-wrapper desktop path,
compositor sharing, native memory reclamation or device-loss recovery. See the bounded
raw-ownership-results Markdown record for exact measurements and limitations.

M1 presentation continuation
-----------------------------------

The three executable trials now run on Windows integrated graphics and Linux software
Vulkan through X11/XWayland. Raw handles own both offscreen and presentation references;
persistent irregular instances exercise a one-time upload, and smoke checks assert
rendering, resize, count commands, cancelled close, minimize/resume and cleanup.
Windows/Linux Native AOT runs and startup Linux scaling at 1.5 and 2 are recorded in
verification/m1-results.md with line/branch coverage and mutation limits. A real Linux
window capture was inspected. This supersedes the historical offscreen-only status.

The actual Windows compositor advertises keyed-mutex D3D11 images and no semaphores;
the pinned imported-image consumer makes a GPU snapshot copy. The binding lacks the
Dawn producer bridge. Native Wayland, physical Linux, macOS, live DPI transitions,
forced device loss and native-memory reclamation remain unqualified. The bounded M1
exit in ADR0004 does not close these production gates or freeze a backend contract.

Composition and engineering decision slice
------------------------------------------

The Windows producer bridge now executes with the matched Dawn header/runtime, compositor
adapter LUID, NT shared texture and keyed mutex. It retains the pinned consumer's GPU
snapshot copy. An independent uniform waveform model, exact min/max/unknown queries,
relative double camera and typed pan/zoom/cursor sample provide a small M2/M3 vertical
slice. Neither milestone is complete. See verification/decision-results.md and ADR0005
for actual tests, coverage, mutation, benchmarks and remaining production gates.

Bounded waveform frame preparation
----------------------------------

The experimental waveform now coalesces camera preparation, retains immutable data in
three CPU geometry slots and uploads cursor overlays independently. See
verification/frame-preparation-results.md and ADR0006 for current evidence. GPU frame
ownership, device recovery, zero allocation and complete M2/M3 acceptance remain open.

M2 public rendering foundation
------------------------------

Core, Rendering, Reference, Skia and WebGPU now provide the reusable offscreen foundation
under ADR0007. See verification/m2-results.md for the six deliverables, public gallery,
actual coverage/mutation/Native AOT evidence and platform limits. M3 interaction and final
presentation qualification are separate. Earlier experimental records remain historical.

First M3 reusable viewport and text reuse proof
-----------------------------------------------

Interaction and Avalonia now provide a reusable typed pan/zoom/select viewport with
bounded immutable CPU geometry. InteractiveGallery demonstrates the native Skia
baseline; TextProbe exercises existing Avalonia shaping and raster extraction.
See verification/m3-slice-results.md, ADR0008 and research/m3-text.md for evidence
and remaining gates. This does not close M3, production glyph-atlas rendering,
WebGPU desktop presentation or input-to-display latency qualification.

Bounded M3 glyph cache and native annotations
---------------------------------------------

ViewportForge.Text now provides append-only padded alpha cells without UI packages.
The Avalonia adapter reuses pinned shaping/raster APIs and an OFL Noto Sans fixture;
immutable Skia text frames survive provider disposal until their last reader retires.
See verification/m3-glyph-results.md and ADR0009. GPU atlas upload/batching/eviction,
complete M3 and display-latency qualification remain open.

M3 integrated interactive viewport
------------------------------------

The bounded M3 integration adds box/toggle selection, snapping/crosshairs, positioned
numeric labels, persistent WebGPU glyph instancing, Windows native-child presentation
and an optional official-SDK MCP command host. See verification/m3-completion-results.md,
ADR0010 and the evidence manifest for current acceptance and limitations. Historical
partial-slice statements above are retained as historical records. Broad M7 platform,
endurance, display-latency and performance objectives remain separately unqualified.

M4 analog waveform integration
--------------------------------

Data owns copied uniform/nonuniform sources, explicit read-only float64 mappings,
exact min/max/unknown summary hierarchies, SIMD construction and acknowledged bounded
stream snapshots. Waveforms owns typed interactions and bounded double-clipped geometry;
Core remains independent of Avalonia and backend packages. WaveformViewer demonstrates
the existing Skia/native-child WebGPU adapters with relative time labels and optional
official-SDK MCP tools. See verification/m4-results.md and ADR0011 for executed scope,
100M data evidence and the CPU-versus-GPU compute decision. Full transfer GPU compute
was slower than CPU SIMD in the tested float32 workload; CPU remains the default.
