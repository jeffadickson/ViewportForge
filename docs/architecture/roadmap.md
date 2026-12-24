# Prioritized roadmap and effort estimates

Text qualification update (2026-12-07): measured WebGPU completed text frames are
useful on the local UHD630 at4K/8K; see performance/text-qualification.md. Retained
rendering-thread allocations were0, but dynamic preparation still allocates and one
observed WebGPU frame exceeded the120Hz budget. The Skia GPU per-image adapter has
a severe dense-text gap relative to cached native Skia blobs; evaluate that reuse
as a separate adapter change preserving ownership/clip/coverage contracts. Native
Skia itself must not be characterized by the per-image adapter's performance.
Display latency, mixed scenes, broad hardware, endurance and update-path allocations
remain separate M7/performance work. No renderer migration was performed.

M5 update (2026-12-06): integer-time digital sources, four-state buses, exact interval
summaries and native timing viewer are implemented under ADR0012.100M mapped data
passed an independent oracle, and Windows managed/AOT native adapters passed the
shared13-tool probe. Bounded acceptance and remaining qualification are tracked in verification/m5-results.md.
Next is M6 symbols/spatial indexing, followed by M7 platform/endurance/release work.
Historical estimates below remain planning ranges, not measured elapsed effort.

Estimates are engineering judgments for one experienced full-time engineer with GPU
workstations available, not commitments. Allow roughly 30–50% uncertainty and additional
calendar time for driver/platform defects. Work overlaps only where dependencies allow.

| Milestone | Remaining acceptance gates | Estimated effort |
|---|---|---|
| M0 | Deep pinned-source survey, complete all architectural dimensions, GUI catalog consultation before reusable controls, exact native/license audit and complete requirement decomposition | 1–2 engineer-weeks |
| M1 | Raw deterministic handles; persistent uploaded irregular workload; Dawn vs wgpu-native executable comparison; external texture/semaphore composition on matching adapters; Linux X11/Wayland; DPI/focus/input; repeat lifecycle and fault paths | 3–6 weeks |
| M2 | Delivered bounded offscreen foundation; see verification/m2-results.md. Complete platform/presentation and release qualification remains M7 | Original 4–7 week estimate is historical, not measured elapsed effort |
| M3 | Delivered bounded integrated viewport; see m3-completion-results.md. Broad input/display and release qualification remains M7 | Original 4–6 week estimate is historical, not measured elapsed effort |
| M4 | Delivered bounded analog sources, exact envelopes, streaming, native viewer and transfer-inclusive compute comparison; see m4-results.md | Original5–8week estimate is historical, not measured elapsed effort |
| M5 | Integer-time digital events, transition compression, four states and buses; interval query LOD; 100M transition campaigns | 4–6 weeks |
| M6 | Schematic/PCB instances, hierarchical indexing, connectivity highlighting; downstream sample integration | 6–10 weeks |
| M7 | Windows/Linux hardware matrix; macOS; AOT release packaging; endurance/device-loss; complete notices and reproducible performance runs | 5–8 weeks |

First: retain current Skia fallback, retire managed wrapper lifetime risk. Demonstrate
explicit ownership with raw handles, including construction failure, repeated resize,
minimized surfaces, timeout and loss. Then negotiate surface capabilities rather than
hardcoding BGRA/FIFO/alpha. Track all losses and never publish invalid state.

Second: implement the imported-image experiment; record compositor and producer adapter
identity, handle types, layouts/ownership transitions, completion fences and failure
cleanup. Measure copies rather than calling it zero-copy from handle import alone.

Third: use persistent uploaded irregular waveform/symbol instances, measure upload
bytes, preparation and cache reuse; include UI input under concurrent streaming load.
Then compare Dawn and matched wgpu-native and repeat on Linux. 8K, discrete GPUs,
multiple windows/adapters, touch and monitor DPI transitions remain qualification gaps.

Production design budgets: explicit cache limits, bounded Channel capacity and backpressure;
immutable dataset blocks, latest-camera notification coalescing (not dropped data),
cancellation and recoverable shutdown; no general process-memory limits. Use existing
ArrayPool/MemoryPool and System.Threading.Channels before considering custom allocators.
Data preparation publishes generations; render owns native/GPU resources. No world float
casts; no invisible analog gaps converted to zero; digital X/Z distinct from absent data.
## M1 continuation disposition

Bounded three-path trials are now delivered on Windows hardware and Linux software,
including raw references, surface capability negotiation, persistent irregular upload,
input/resize/suspend and Native AOT. Startup Linux scaling1/1.5/2 is exercised.
This supersedes the corresponding unimplemented entries in the historical M1 row.
Remaining integration qualification is estimated at 2–4 engineer-weeks with appropriate
hardware: matched wgpu-native comparison; external-image producer bridge; live monitor
transitions/focus; native Wayland; forced loss and native-memory reclamation. It is not
silently counted as completed. Refer to verification/m1-results.md and ADR0004 before
freezing production backend contracts. M2–M7 effort ranges above remain estimates.

## Decision experiment continuation

The approved small M2/M3 slice and focused Windows composition experiment are delivered
as experiments, not full milestone completion. Shared WebGPU composition now works on the
tested matching Windows adapter, and a1M interactive waveform plus1M/10M exact envelope
benchmarks give a basis to continue. See ADR0005 and verification/decision-results.md.

Prioritize remaining M2 contracts/precision/reference primitives and M3 selection/text/
command coverage around this vertical slice, rather than implementing every primitive
before user-facing validation. Still qualify native-memory loss/timeout recovery,
platform composition/fallback policy and copy/presentation latency before production
commitment. The existing milestone effort ranges remain rough engineering estimates;
this experiment does not subtract an invented number of engineer-weeks or close all M2/M3.

## M3 continuation checkpoint

The first public interaction/Avalonia adapter and gallery are implemented. Three
lifetime-fixed CPU buffers retain immutable frames and scaling, and a separate
TextProbe demonstrates reuse of pinned Avalonia shaping/raster APIs. These are
bounded slices, not full M3 closure. See verification/m3-slice-results.md and
research/m3-text.md. The historical M3 estimate is not automatically reduced by
an invented amount of effort. Prioritize licensed deterministic fonts and glyph-mask
proof, then completion-safe GPU atlas/text integration, reusable WebGPU hosting,
remaining selection/command operations and actual input/display tracing.

## M3 glyph-cache checkpoint (2026-12-05)

The deterministic font fixture, bounded CPU alpha cache, retained native image frames
and public Skia annotation path are implemented; see verification/m3-glyph-results.md
and ADR0009. CPU ownership is append-only, with explicit saturation and no eviction.
Prioritize a backend-independent glyph batch/mask-transfer contract, then the WebGPU
texture/view/sampler/upload/pipeline and completion-aware ownership. Do not claim the
current Skia images are a WebGPU atlas. Shader differential tests, DPI/device-loss
invalidation, interleaved ordering and actual presentation remain open. Remaining
M3 includes richer interactions/axes and command/MCP exposure. The original 4–6 week
estimate remains a planning range, not a measured schedule or subtraction formula.

## M3 completion continuation (2026-12-05)

The integrated bounded viewport now delivers the original M3 feature set: pan/zoom,
selection/hit testing, grids/numeric axes, shaped glyph cache+GPU atlas, public gallery
and completion-aware instrumentation. The shared command registry is also exposed via
optional bounded official-SDK MCP. See ADR0010 and m3-completion-results.md for executed
acceptance and exact limits. Historical open-M3 entries above are superseded only for
this bounded feature set, not for broader platform/text/performance requirements.

Next priority is M4 analog data: immutable uniform/nonuniform blocks, memory mapping,
streaming backpressure and spike-preserving reduction, with independent numeric oracles.
Estimate5–8engineer-weeks remains an estimate, not a promise. M5–M7 estimates above remain
unchanged. First retire cold-label UI preparation and scene-index scalability when
representative larger workloads show their costs; do not build speculative allocators.
M7 must still qualify physical Linux/discrete/macOS, live DPI/input, multi-adapter native
surfaces, driver loss, endurance, GPU timestamps/display latency and release dependencies.

## M4 continuation

The bounded analog implementation is delivered under ADR0011 and m4.sdoc. Refer to
m4-results.md/m4-evidence.json for acceptance and exact executed scope; the original
5–8week estimate is historical planning, not measured elapsed engineering effort.
Copied/mapped uniform and copied nonuniform data, exact f64 hierarchies, bounded
streaming, an interactive native viewer and independent f32 compute comparison are
the current boundary.100M mapped data has executed an independent full/bin oracle.
CPU SIMD remains the default because full-transfer compute lost to equivalent CPU
work in the tested experiment.120Hz, all-app zero allocation and input latency remain
unqualified; current4K overview exceeded the8.33ms completed-rendering objective.

After M4 verification, prioritize M5 integer-timestamp digital data and four-state
semantics as its own bounded vertical slice; do not infer analog double-offset handling
qualifies100M digital transitions. Retain M7 work for hardware/platform expansion,
native memory/endurance, loss/recovery, display timing and release packaging. Optimize
uniform offset lookup, cursor-only uploads and metadata append costs only after
representative downstream workloads justify the work. No custom allocator is proposed.
