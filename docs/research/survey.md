# Architectural survey — 2026-12-03

## Evidence and depth

This is a first-pass architectural survey, not a completed source audit of every
renderer. `repository-status.json` records live GitHub metadata, including failures;
`source-manifest.json` records README URLs and SHA-256 hashes actually fetched.
Unarchived status and recent pushes are activity signals, not promises of maintenance.
Raw upstream documents remain in the local E: research artifacts. No upstream code or
artwork was copied into the implementation. Mutable branch URLs are bounded by the
recorded document hashes; immutable commit pinning remains needed for deeper audits.

The table distinguishes architectural candidates from components qualified by execution.
For all rows other than the executed .NET spikes: allocation behavior, GPU fence ordering,
large-coordinate accuracy, AOT deployment and performance are **unqualified**. A README
claim is not evidence of a tested capability. Project-level licenses below are triage;
exact file and transitive notices must be inspected before source reuse/distribution.

## Applications

| Project and primary source | Rendering/data architecture and transferable technique | Reuse and remaining investigation |
|---|---|---|
| [Zed/GPUI](https://github.com/zed-industries/zed/tree/main/crates/gpui) | GPU UI with platform-specific rendering/text; scene batching and glyph caching are relevant. GPUI README describes host-specific platform/text setup and pre-1.0 evolution. | Study bounded scene/atlas lifetimes, not the full UI framework. Zed repository is mixed GPL/Apache; exact GPUI file licensing must be checked. Rust integration adds ABI/build cost; no .NET AOT evidence. |
| [Ghostty](https://github.com/ghostty-org/ghostty) | Dedicated reader/writer/render thread architecture; [official features](https://ghostty.org/docs/features) identify Metal on macOS and OpenGL on Linux. Demand-driven redraw and cached glyphs are useful directions. | MIT project; study architecture without importing terminal semantics. Windows is not a qualified host. Inspect render-state lock handoff and GPU retirement before transferring design. |
| [Alacritty](https://github.com/alacritty/alacritty) | Cross-platform OpenGL terminal; viewport-sized cell rendering decouples visible work from scrollback. | Apache-2.0; architecture reference, not engineering renderer. Source-level batch flushing, rasterizer and fence audit remains open. |
| [WezTerm](https://github.com/wezterm/wezterm) | GPU terminal/multiplexer. Its text/cell model is useful for virtualization but not arbitrary CAD geometry. | Exact mixed license reported NOASSERTION by metadata; inspect LICENSE and renderer subtree. Current backend, atlas invalidation and threading audit remains open. |
| [Windows Terminal/AtlasEngine](https://github.com/microsoft/terminal/tree/main/src/renderer/atlas) | [Atlas README](https://github.com/microsoft/terminal/blob/main/src/renderer/atlas/README.md) separates settings update, background, cursor and text batches, with D3D and D2D backends. Source separates locked state access from rendering outside the console lock. | MIT; useful glyph cache/frame scheduling ideas. Windows-specific D3D11/DirectWrite is not a portable subsystem. Do not replicate its legacy primitive-to-glyph conversion layers. |
| [Kitty](https://github.com/kovidgoyal/kitty) | GPU terminal and text/image protocol implementation. Shader/atlas and visible-cell batching are research targets. | GPL-3.0 metadata: no source incorporation into this MIT project without a separate licensing decision. Current README.md fetch failed (alternate documentation layout); deep source audit open. |
| [Rio](https://github.com/raphamorim/rio) | Rust GPU terminal; renderer separation is relevant to a host-independent backend. | MIT. Inspect current Sugarloaf source and pinned wgpu version before asserting concrete synchronization/text behavior. |
| [ImPlot](https://github.com/epezent/implot) | Immediate-mode plotting on Dear ImGui; accepts double/integer inputs and emits GPU-consumable draw data. | MIT. Strong plotting/interaction reuse candidate via native interop for tools, but does not supply the requested Avalonia-native reusable subsystem. Double input does not establish end-to-end GPU precision. |
| [Dear ImGui](https://github.com/ocornut/imgui) | Draw-list batching with clip rectangles and backend integration. Useful for diagnostic tooling and explicit draw-command ownership. | MIT; README.md path fetch failed (README is elsewhere). Inspect index limits, font atlas updates, docking backend and per-frame allocation before integration. Not the application UI baseline. |
| [GTKWave](https://github.com/gtkwave/gtkwave) | Waveform viewer/file ecosystem: investigate event representation, visible-time queries and format interoperability rather than replacing parsers casually. | GPL-2.0 metadata; source reuse requires exact licensing review. Native parser reuse should be evaluated separately from GUI reuse. Reduction/spike correctness and current graphics path remain unqualified. |
| [Surfer](https://gitlab.com/surfer-project/surfer) | Rust waveform viewer with native/web builds; message/state/render separation and remote waveform control are relevant. Official site describes embedding/integration. | EUPL-1.2, not MIT; no source reuse. The initial GitHub lookup was a wrong host (404), corrected to GitLab. [Official site](https://surfer-project.org/) and current GitLab README inspected through web. Backend lockfile/fence audit remains open. |
| [KiCad GAL](https://github.com/KiCad/kicad-source-mirror/tree/master/common/gal) | Domain-specific graphics abstraction and cached engineering geometry are a close architectural analogue. | GPL-3.0 metadata; independently implement from behavior, not copied source. Source-level large-world conversion, cached groups, picking and OpenGL/Cairo behavior need focused audit. |
| [LibrePCB](https://github.com/LibrePCB/LibrePCB) | Native EDA application; engineering units, selection and symbol reuse are more relevant than generic widget abstractions. README lists Qt/OpenGL dependencies. | GPL-3.0; no source reuse. Inspect exact current scene caching and numeric types before making compatibility claims. |
| [PlotJuggler](https://github.com/facontidavide/PlotJuggler) | Time-series exploration; current README discusses GPU acceleration and WebAssembly. Its evolving current architecture must not be inferred from old Qt-era descriptions. | MPL-2.0 metadata; investigate reusable data/transform plugins and deployment separately. Current renderer/threading/large-data implementation remains a follow-up. |

## Graphics and text components

| Component / primary source | Fit, graphics/text/batching and ownership questions | Reuse decision |
|---|---|---|
| [WebGPU specification](https://www.w3.org/TR/webgpu/) | Explicit buffers, encoders, validation and submissions; portable shader model. Does not standardize portable native external-texture export for Avalonia. | Leading API model. Backend extension interoperability must be proven; browser behavior is not native ABI qualification. |
| [wgpu](https://github.com/gfx-rs/wgpu) | Rust graphics API abstraction; relevant render/compute/validation stack. | Prefer native C ABI for .NET rather than owning a Rust object ABI. API-specific support/limits must be probed per adapter. Apache/MIT source license review per files. |
| [wgpu-native](https://github.com/gfx-rs/wgpu-native) | C API over wgpu-core with its own native extensions/header. | Leading alternative runtime; header/runtime lockstep is mandatory. No executable prototype yet; do not infer Dawn ABI interchangeability. |
| [Dawn](https://dawn.googlesource.com/dawn) | Chromium WebGPU implementation, native D3D12/Metal/Vulkan/OpenGL and Tint WGSL compiler. | Executed indirectly via WebGPUSharp. BSD-3-Clause plus third-party notices. SharedTextureMemory/SharedFence native extensions need explicit binding and platform checks. |
| [Silk.NET](https://github.com/dotnet/Silk.NET) | Broad low-level generated .NET bindings, including WebGPU. README distinguishes 2.X maintenance and 3.0 work. | MIT; candidate raw API, not automatically current with selected native header. Existing release/runtime matching, callback ABI, source-generated interop and AOT need an executable comparison. |
| [Veldrid](https://github.com/veldrid/veldrid) | Managed graphics abstraction; README lists Vulkan/Metal and other APIs. Adds an additional resource abstraction over desired backend. | MIT; no evidence that new layer solves Avalonia composition. Last push metadata is recorded, not an assertion of abandonment. Not shortlisted ahead of native WebGPU proof. |
| [Skia](https://skia.org/) / [SkiaSharp](https://github.com/mono/SkiaSharp) | Existing path/text rasterization and caches; .NET CPU raster and Avalonia custom-draw paths executed. Persistent SKSurface/SKPaint avoid inner-loop allocation in the offscreen spike. | Reuse baseline/fallback. SkiaSharp 2.88.9 matches cached Avalonia 11.3.23 experiment; newer SkiaSharp 3.x migration is a separate compatibility check. MIT wrapper/BSD native and third-party notices. |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) | Host adapter only; custom Skia drawing, native children and [composition interop](https://docs.avaloniaui.net/api/avalonia/rendering/composition/icompositiongpuinterop). Interop reports adapter LUID/UUID, handle/synchronization types and loss. | Reuse desktop host. Native child demonstrated on Windows only. Imported-image composition is not implemented, so zero-copy is not claimed. |
| [Vello](https://github.com/linebender/vello) | Rust high-performance vector renderers; compute/vector rendering design reference. | Apache/MIT. Potential native service/ABI option, but general path engine is not yet shown necessary for specialized engineering batches. No .NET/AOT execution. |
| [SDL3 GPU](https://wiki.libsdl.org/SDL3/CategoryGPU) | Portable GPU buffers/pipelines/transfers with native presentation integration; separate shader format requirements. | zlib; credible alternative if WebGPU interop fails. Do not add a second window/event system to Avalonia without a demonstrated advantage. No prototype yet. |
| [bgfx](https://github.com/bkaradzic/bgfx) | Cross-platform render abstraction, resource handles and command submission. | BSD-2-Clause; established alternative, but native distribution/shader toolchain and .NET binding lifecycle need qualification. |
| [ComputeSharp](https://github.com/Sergio0694/ComputeSharp) | C# GPU shaders over DX12/D2D1. Useful Windows compute experiment, not a portable primary backend. | MIT; optional CPU/GPU reduction comparison only after transfer costs are modeled. Source generation differs from runtime compilation; inspect exact AOT path. |
| [ILGPU](https://github.com/m4rs-mt/ILGPU) | Managed compute compilation and accelerator execution, not presentation. | Exact license reported NOASSERTION; inspect licenses. Runtime kernel generation/AOT compatibility is an unresolved blocker for the baseline. No dependency added. |
| [HarfBuzz](https://github.com/harfbuzz/harfbuzz) | Established text shaping; does not itself provide a complete GPU glyph cache/viewport renderer. | Reuse via existing host/native integration before writing shaping. Metadata cannot identify one SPDX license; inspect exact bundled notices. |
| [FreeType](https://freetype.org/) | Established font rasterization. Complements shaping, not replacement for it. | FTL/GPL options require exact choice/notice inspection. Avoid adding duplicate font runtimes if Skia/host already supplies required rasterization. |
| [glyphon](https://github.com/grovesNL/glyphon) | README describes wgpu atlas sampling and 2D text; a direct Rust/wgpu component, not a .NET package. | Study atlas eviction/growth and upload scheduling; native wrapping would add ABI cost. Exact license file still needs inspection. |
| [cosmic-text](https://github.com/pop-os/cosmic-text) | Advanced shaping/layout with swash rendering in Rust; richer text stack than necessary for numeric labels alone. | Apache/MIT source checks needed; consider if complete international text cannot be delegated to host. No direct .NET execution. |

## Existing .NET solutions: reuse before build

| Candidate / source | Actual fit and concrete gap | Decision |
|---|---|---|
| [ScottPlot](https://github.com/ScottPlot/ScottPlot) | Mature plotting API; MIT. Reuse for ordinary plots rather than building every chart feature. No demonstrated satisfaction here of backend-independent EDA storage, custom persistent GPU batches and zero-allocation 120 Hz at the mission scale. | Keep as downstream/application alternative and future differential plotting baseline. No migration or broad replacement justified by this spike. |
| [OxyPlot](https://github.com/oxyplot/oxyplot) | Portable plot model and UI adapters; MIT. Conventional plotting does not establish arbitrary CAD/schematic/GPU resource semantics. | Reuse where plotting alone meets application need. Not selected as complete framework core. |
| [LiveCharts2](https://github.com/beto-rodriguez/LiveCharts2) | Current README describes a drawing-engine-independent architecture and Skia support; MIT. Do not characterize it as necessarily Skia-only. | Evaluate chart consumption before custom axes/series. Mission-specific persistent batches and native integration are not qualified. |
| [Interactive Data Display](https://github.com/microsoft/InteractiveDataDisplay.WPF) | GitHub explicitly reports archived=true. WPF adapter does not meet cross-platform Avalonia baseline. | Do not select for a new framework foundation; can remain a behavioral reference. |
| [LightningChart .NET](https://lightningchart.com/net-charts/docs/) | Vendor docs describe DX9/DX11 and WARP with Windows WPF/WinForms/UWP integration. Commercial GPU scientific charting is a real reuse alternative. | Good buy-versus-build candidate for Windows plotting consumers. Platform/UI/license scope differs from MIT cross-platform framework. Performance claims have not been reproduced. |
| [SciChart](https://www.scichart.com/) | Commercial scientific/GPU charting is an additional candidate; exact current .NET platform and AOT terms not audited in this pass. | Keep evaluation open; do not reject on presumed capability or license without inspection. |

## Binding-specific findings

[WebGPUSharp](https://github.com/EmilSV/WebGPUSharp) 0.5.8 was restored from NuGet,
built and executed through Dawn/D3D12 on the installed Intel UHD 630. Package contents
include native runtimes for Windows, Linux and macOS x64/arm64. Only Windows x64 was
executed. A native AOT publication was also executed; see verification evidence.

The actual managed base class has no IDisposable API. Its managed objects allocate
and rely on finalizer-owned handles; the trial fails the production ownership gate.
The source exposes a raw FFI layer, but no raw-layer lifecycle qualification has run.
Do not release a borrowed raw handle belonging to a wrapper: that risks double release.

[trivaxy/wgpu.NET](https://github.com/trivaxy/wgpu.NET) metadata last records a 2023
push; it is not the preferred new binding without an explicit header/runtime audit.
[Alimer.Bindings](https://github.com/amerkoleci/Alimer.Bindings) is the corrected
repository link (the first alimer/alimer-bindings lookup failed). NuGet lists
Alimer.Bindings.WebGPU 1.6.0; its exact header/runtime and AOT compatibility remain open.

## Focused follow-up audit

For each shortlisted backend, inspect pinned source/header revisions, text shaping
and font fallback, batch limits/flush triggers, native/managed/GPU budgets, threads
and synchronization, clipping/virtualization, world-coordinate conversion and loss
recovery. The broad table deliberately records unknowns instead of inventing these
properties from library names. Complete these audits before final backend selection.