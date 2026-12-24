# M2 rendering foundation acceptance

M2's six original deliverables are implemented and accepted within the explicit
offscreen foundation scope below. This is not M3 interaction/text/hosting or M7 release,
complete hardware-matrix, native-memory, presentation-latency or 120 Hz qualification.
Run: `m2-20261204-172240`, 2026-12-04. Baseline: `2627544`.
Implementation: `f0f4429`; malformed CLI integer follow-up: `2ce1774`.
See [API conventions](../architecture/m2-foundation.md), [ADR0007](../decisions/0007-m2-rendering-foundation.md),
[reproduction](m2-reproduction.md) and [machine-readable evidence](m2-evidence.json).

## Deliverables and requirement closure

| Original M2 deliverable | Implementation | Bounded verification |
|---|---|---|
| Backend contracts | Core/Rendering, IRenderBackend, typed status/ticket/statistics | ArchitectureTests, common contract/lifecycle tests; no UI/backend reference in Core |
| Resource management | FrameScheduler; per-device native callback owners; three persistent upload regions; staged target replacement | Reservation/order/cancellation/generation/state-model tests; triple-slot Busy; native fault seams; device destruction/isolation; idempotent disposal |
| Batched primitives | 64-byte records, bounded batch; triangle-expanded rectangles/circles/thick round segments, per-instance clips/ordered premultiplied blending | Independent analytical coverage; GPU/reference differential at fractional edges and near input limit; clipped workload; one draw per nonempty batch |
| Camera transformations | Immutable value Camera2D; double-relative projection/inverse/pan/zoom; Int128 timestamp subtraction | Seeded camera properties, fractional/ULP regressions and malformed/overflow/underflow checks |
| Reference rendering | Independent CPU SDF/quantized RGBA8 compositor; separate persistent Skia baseline | Pixel-center, shape/cap/corner, clip, order, opacity, missing-input rejection and Skia interior/edge comparisons |
| Automated tests/benchmarks | Public PrimitiveGallery handler; xUnit/CsCheck/Coverlet/Stryker/BDN; CPU and opt-in GPU CI definitions | Actual Windows/Linux/AOT runs below; workflow definitions updated but no remote CI dispatched |

VF-M2-CONTRACT-001, PRECISION-001, BATCH-001, OWNERSHIP-001, REFERENCE-001 and VERIFY-001
are Verified for the bounded statements in m2.sdoc. The broader original VF requirements
remain Draft where later milestone acceptance is open. Stable requirement IDs are not
reused for unrelated claims. Core source is reusable; historical experiments remain
separate and are not relabeled as production code.

## Functional and platform evidence

- Windows M2: 53 passed, 0 failed/skipped with explicit physical GPU opt-in. Existing
  rendering/interaction: 84 passed; independent model: 13 passed. Total 150 across these
  three scopes. Normal build reports zero warnings/errors.
- CPU-only M2: 43 passed, 10 explicitly skipped native cases. CPU CI is not GPU qualification.
- Linux M2: 53 passed, 0 failed/skipped in actual software-Vulkan qualification; llvmpipe is a
  CPU adapter. Physical-required gallery correctly rejects it. Never substitute this
  for physical Linux qualification.
- Windows Intel UHD 630, D3D12 driver 31.0.101.2141; i5-10505, Windows 11
  10.0.26300.10075; SDK 10.0.404/runtime 10.0.15. Linux WSL Ubuntu 24.04,
  Mesa 25.2.8/LLVM 20.1.2 llvmpipe Vulkan, isolated native Linux source/build directory.
- Windows and Linux Native AOT locked publishes passed. Reference, Skia and WebGPU
  native executables each rendered 30 measured frames. Dedicated RID locks propagate
  to all five libraries and the sample. Normal locked restore passed afterward.
  Linux packages explicitly deliver libSkiaSharp.so; ldd resolves Fontconfig and other
  system dependencies. No machine-specific native dependency files are committed.

The source was normalized to LF/one final newline after initial BDN measurement.
BDN input hashes and accepted-source hashes are retained separately rather than
silently relabeling pre-normalization results. Final native tests, gallery measurements
and both AOT publications were rebuilt from the normalized source. This is a whitespace
change, not a claimed performance optimization. Check hashes when replaying raw artifacts.

## Actual measurements

Timing is CPU raster or CPU encoding/submission/queue completion, as named. It is not
isolated GPU timestamp time or presentation/input latency. Public gallery workload is
deterministic and uses camera-relative projection from a 1e12 world origin. Warmups: 8.
There were no other ViewportForge qualification jobs alongside the performance runs;
the shared workstation was not exclusively reserved.

| Path / framebuffer / visible count | Frames | p50 ms | p95 ms | p99 ms | Worst ms |
|---|---:|---:|---:|---:|---:|
| Reference CPU / 320x180 / 256 |120|2.0669|2.5168|2.7349|3.4531|
| Skia CPU / 320x180 / 256 |120|0.5823|1.0721|1.3333|1.9787|
| WebGPU completion / 1280x720 / 4096 |120|1.3864|1.4724|1.6109|1.6585|
| WebGPU completion / 3840x2160 / 4096 |120|1.2947|1.4872|1.6417|1.7245|
| WebGPU completion / 7680x4320 / 4096 |30|1.3769|1.5450|1.5499|1.5499|
| WebGPU heavily clipped / 1280x720 / 4096 |120|0.8448|0.9220|0.9419|1.0148|

All these warmed render-thread loops measured 0 managed bytes. A nonempty GPU batch
used one draw per frame and uploaded 262144 bytes/frame at 4096 records. Persistent
buffer capacity is three regions; payload including target was 33964032 bytes at 4K
and 133496832 bytes at the 8K offscreen resolution. These are payload calculations,
not measured process/native/driver memory. The 8K test uses a texture, not an 8K display.
Larger targets being similar/faster in this short sample is not a scaling speedup claim.

BenchmarkDotNet 0.15.8 ShortRun (1280x720, same primitive input, three measured iterations):

| Path | Count | Mean us | 99.9% error us | Managed bytes/op |
|---|---:|---:|---:|---:|
| Reference CPU |256|10321.2|12311.8|0|
| Reference CPU |4096|21227.7|11685.9|0|
| Skia CPU |256|693.7|405.4|0|
| Skia CPU |4096|11687.1|10859.6|0|
| WebGPU encode/submit/completion |256|451.5|126.5|0|
| WebGPU encode/submit/completion |4096|1546.3|797.7|0|

All six benchmark rows executed; no NA results are counted. Confidence intervals are
wide, so no precise universal ratio is justified. Skia edge coverage differs from the
analytic renderer. Whole-window/application allocations and native driver allocations
are not measured by MemoryDiagnoser/current-thread counters. The old experimental
waveform's status strings still allocate; these results do not retroactively change it.

![Actual Windows physical WebGPU export](images/m2-gallery.png)

The diagnostic PNG was visually inspected for circles, rectangles, thick strokes,
clipping and colors. It is an offscreen export, not a desktop screenshot or fabricated
render. Export/readback/PNG encoding are outside normal timing and allocation scopes.

## Coverage, mutation and randomized inputs

Coverlet Release, Windows physical scope:

| Assembly scope | Lines | Branches |
|---|---|---|
| Five reusable libraries combined |346/362 =95.58%|463/556 =83.27%|
| Core |30/32|69/70|
| Rendering |23/24|48/50|
| Reference |47/49|83/90|
| Skia |40/43|67/88|
| WebGPU |206/214|196/258|
| Gallery executable/handler in test process |48/87|44/94|
| Combined libraries + gallery |394/449 =87.75%|507/650 =78.00%|

Child-process CLI/export/AOT execution, native Skia/Dawn/driver internals and shader
branch coverage are not measured by this managed report. Actual pipeline creation
validates WGSL on the executed backends; it does not imply headless CI shader execution.

Stryker.NET 5.2.0, two sessions, CPU-only. Core score 76.92%: 90 killed, 25 survived,
2 no coverage, 10 ignored, 0 timeout. Scheduler score 83.95%: 68 killed, 11 survived,
2 no coverage, 12 ignored, 0 timeout. Reference score 81.22%: 185 killed, 39 survived,
1 timeout, 4 no coverage, 3 compile errors, 15 ignored. Timeouts are not counted as
killed in these counts. Native/GPU/Skia FFI paths are not mutated; actual native
fault/lifetime tests cover selected boundaries instead. Scores have no production
pass threshold and survivors are not all declared equivalent. Initial Core campaigns
70.09/72.65 prompted stronger color/field and camera contract assertions.

Reproducible seeds: camera exact-property 5646120400001 (1000 samples); scheduler
5646120400002 (200 capacity bursts, 100 operations each, action seed 12042026+capacity);
reference translation 5646120400002 (200 samples); raw float color fuzz 5646120400003
(5000 samples); nonbinary camera/anchor/ULP properties 5646120400004 (5000 samples).
The scheduler generator reuses deterministic traces per capacity, not 20000 distinct
random command histories. Malformed-input sweeps challenge every geometry/clip/color
field. Hand-derived oblique-stroke/cap, circle-radius and rectangle-corner coverages
exercise the reference independently of the GPU formula. No minimized counterexample
was produced by these passing finite property campaigns. No Dafny tool was found; no
formal proof or generated verified C# is claimed.

## Reviews, remaining limits and next milestone

Five independent simulated perspectives and one consolidated post-fix source review
are recorded in m2-review-dispositions.md. Important findings received failing regression
tests and corrections: reverse submission, reservation leakage, map timeout state,
resize rollback, thread/timeout/accounting contracts, fractional clipping including Skia,
and numerical bounds. A legal 1e6 line failed the 2/255 threshold (112 versus 115);
the explicit 8192 limit and near-limit fixtures replace that unsupported range. These
tests qualify finite cases, not a universal AA accuracy proof.

Read timeout injection registers a real MapAsync and tests terminal cleanup; map-failure
injection occurs after a successful real callback. They are not physical driver timeout
or native non-success-status qualification. Error callback lifetime still relies on
the pinned C API's loss/cancellation guarantees after failed/timed-out device creation.
Native heap reclamation, all creation-failure schedules and long endurance remain M7.
Malformed CLI integers initially escaped as unhandled FormatException; the follow-up
observed that failure, then verified validation exit2 for format/overflow errors.
Offscreen adapter metadata is immutable/readable across threads; render operations and
mutable telemetry are owner-checked. CLI currently ignores surplus positional arguments
after its four numeric values; unknown switches are rejected and tested.

Remaining M3: interactive host adapter, command registry/MCP exposure, pan/zoom UI,
selection/hit testing, grids/axes, shaping/glyph atlas, input/display tracing. The earlier
Windows D3D11 composed snapshot-copy path remains provisional; these D3D12 offscreen
measurements cannot be subtracted from its different workload to invent copy overhead.
Physical Linux/macOS, live DPI/multi-adapter hosting, input-to-display latency, universal
shader error bounds and release notice completeness remain explicit qualification work.
