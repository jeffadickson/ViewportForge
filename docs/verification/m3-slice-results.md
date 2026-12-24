# First M3 reusable viewport and text reuse evidence

M2 remains complete within ADR0007's bounded offscreen scope. M3 is in development:
this delivery supplies the reusable interaction/Skia host slice and a separate text
reuse proof. It does not close M3 or qualify WebGPU presentation, glyph atlases,
120 Hz, input-to-display latency or the full engineering interaction feature set.

Run: m3-20261204-203202, 2026-12-04. Base commit: 5bb892c.
Implementation commit: f335eda. Bulk artifacts live under
CODEX_ARTIFACT_ROOT or E:/Artifacts, ViewportForge/windows-x64/<run>. Source hashes,
artifact hashes and exact counts are in m3-slice-evidence.json. Reproduction is in
[m3-slice-reproduction.md](m3-slice-reproduction.md); decisions in
[ADR0008](../decisions/0008-m3-interactive-baseline.md). This is local evidence;
workflow definitions were updated but no GitHub CI was dispatched or push performed.

## Implemented scope

- UI-independent Interaction: copied double-world rectangle scene (maximum 4096),
  typed pan/anchored zoom/select/reset/undo/redo/resize, stable identifiers, 32 history
  entries, atomic malformed input rejection and creating-thread ownership.
- Complete bounded geometry preparation: double culling before float conversion,
  half-open reverse paint-order hit testing, bounded nice grids/origin axes, original
  selection boundaries and untouched caller storage on capacity failure.
- Avalonia adapter: DIP-to-physical input, scaling notifications, coalesced status
  updates outside rendering and directly leased Skia drawing with local clipping.
  Three fixed 8192-primitive arrays (1,572,864 payload bytes) remain fixed across
  detach/reattach. Geometry/scaling are immutable for borrowers; saturation defers
  publication. Explicit disposal retires producer ownership without freeing live readers.
- InteractiveGallery: large origin 1e12, native buttons/input, typed-operation smoke,
  resize, rendered-frame counters and explicit control disposal on window close.
- TextProbe: existing Avalonia shaping/fallback and public GlyphRun extraction,
  installed-font fidelity comparison, fixed 1024x128 native rasters and copied pixel
  buffers. It is an experiment, not a production font or atlas implementation.

No new shaper, geometry allocator or gesture framework was introduced. The shared
Skia painter was extracted from the existing M2 backend. Core remains UI-independent.
The GUI registry/reuse assessment and pinned primary text sources are documented in
[the design](../superpowers/specs/2026-12-04-m3-viewport-slice-design.md) and
[text research](../research/m3-text.md).

## Functional and platform checks

Windows: SDK 10.0.404, runtime 10.0.15, i5-10505, Windows 11 10.0.26300.10075.
Linux: WSL Ubuntu 24.04, same SDK/runtime, native Linux source/build storage, X11
software/native composition. These host checks do not establish physical Linux GPU
qualification. The hardware matrix and macOS remain open.

- Final Windows solution run: 180 passed, zero failed, 17 explicitly skipped native/GPU
  cases across five test assemblies, with native desktop opt-in and physical-GPU test opt-in disabled.
- New viewport tests: 44 passed, zero failed/skipped on Windows and Linux. Include
  negative bounds/input, thread rejection, history model, independent pixel geometry
  fixtures, huge coordinates, buffer saturation/retirement, identity and scaling.
- M2 rendering regression: 43 CPU cases passed, 10 native/GPU cases explicitly skipped.
  Shared Skia painter extraction is included. No new physical GPU qualification is claimed.
- Earlier independent engineering model regression: 13 passed, zero failed/skipped.
- Windows and Linux isolated native text xUnit checks: 3 passed on each platform, including 10,000 raw UTF16 pairs and the
  native desktop raster proof. Desktop opt-in is distinct from physical-GPU opt-in.
- Windows and Linux gallery smoke passed: anchored zoom, pan, selection, undo/redo,
  resize, rendered-frame progress and close. It invokes typed operations, not native
  pointer event automation. Windows screen pixels were not inspected.
- Windows and Linux Native AOT gallery smoke passed with separate RID lockfiles;
  normal locked restore passed afterward. Both TextProbe native AOT smokes also passed.
  No AOT warning was observed in these publish logs. Exact executable hashes are
  retained in the evidence/artifacts, rather than redistributing binaries in Git.
- Actual Linux gallery capture at 1.5 startup scaling was inspected: grid, selection,
  rectangles, status and buttons rendered without painting over neighboring controls.
  This does not establish live monitor transition, actual pointer routing, or detach
  stress under the real compositor.

![Native Linux Skia baseline at 1.5 startup scaling](images/m3-slice-linux-150.png)

## Reproducible properties and fuzz inputs

CsCheck 5.0.1: pan/history seed 5646120403001, 5,000 cases; half-open hit oracle seed
5646120403002, 5,000 cases; raw float zoom/geometry seed 5646120403003, 10,000 cases.
Text UTF16 pair oracle seed 5646120403101, 10,000 cases. These finite campaigns found
no counterexample; they do not prove arbitrary numerical or Unicode correctness.
Malformed null/UTF16/length input is rejected before shaping and preserves the last
accepted label. Oversized valid labels are rejected by raster admission separately.

## Coverage and mutation scope

Coverlet 6.0.4, Release. The viewport suite measures Interaction at 98.27% line and
96.66% branch coverage. ViewportController itself covers 110/112 lines. Pool tests
cover 20/22 pool lines (90.9%) and 78.94% branches, plus all lease/slot lines. The
Avalonia assembly aggregate is only 43.58% line/33.33% branch: EngineeringViewport's
native event/lifecycle paths are largely outside unit coverage (8/40 lines,
6.45% branches). Native smoke execution is not silently counted as instrumented
coverage. UI routing, long-duration compositor lifetime and all error branches remain
unmeasured or incomplete.

The separate text native coverage run measures TextProbe at 94.5% line/67.27% branch.
RasterProof: 58/58 lines, 65% branches. TextInput.TrySet: 100% line/branch coverage;
its assertion harness lowers the enclosing class branch percentage. Native host
font/layout internals are not instrumented. M2 regression covers the extracted
SkiaCanvasPainter at 100% line/96.15% branch, separately from the new viewport suite.
Different scopes are not compared as if they were equivalent.

Stryker.NET 5.2.0, two workers per run, real SDK MSBuild:

| Scope | Result | Remaining evidence gaps |
|---|---|---|
| Interaction initial | 55.29%; 188 killed, 149 survived, 3 no coverage, 18 ignored | Weak geometry checks exposed; independent fixtures added |
| Interaction after fixtures | 81.18%; 276 killed, 63 survived, 1 no coverage, 18 ignored | Surviving boundary/visual variants remain; score is not correctness proof |
| Frame publication only | 83.67%; 41 killed, 4 survived, 4 no coverage; 7 compile errors, 136 ignored outside scope | Native UI event code was not mutated |
| Text initial file scope | 59.46%; 22 killed, 9 survived, 6 no coverage | Included verification harness strings/assertions; not a useful validator-only score |
| Text validator only | 100%; 11 killed, zero survived/no coverage | Assertion harness explicitly excluded; no shaping/raster mutation qualification |

The final validator-only run explicitly excludes its assertion harness using a
reasoned Stryker comment; no raster/native FFI code is mutated. Its final result is
recorded in the machine-readable evidence. Original Debug test outputs are rebuilt
after mutation, and Release tests are rerun. No general memory caps were imposed.

## Text reuse result and limits

Seven fixtures: empty, engineering numbers/units, combining marks, Arabic joining,
mixed direction/digits, a deliberately missing U+10FFFF and CJK/Devanagari fallback.
Extracted glyph runs preserve actual fallback font objects, glyph IDs, clusters,
advances, offsets and visual order. Two 1024x128 surfaces plus two fixed RGBA buffers
account for at least 1 MiB native pixel storage and 1 MiB managed pixel storage;
this excludes native font/layout caches and temporary shaped-run allocations.

Windows: 106 glyphs, Segoe UI plus Yu Gothic UI/Nirmala UI fallback, one reported
missing glyph. Linux: 107 glyphs, DejaVu Sans, nine reported missing glyphs because
additional fonts are unavailable. Both reproduced direct pinned-host pixels exactly
for every fixture, including native AOT. This proves adapter fidelity for those
installed fonts/fixtures, not independent Unicode conformance or complete fallback.
No system font binaries were copied or redistributed. Deterministic OFL fixtures,
individual glyph masks, color/vertical glyph formats and GPU atlas ownership remain
open. Normal-frame readback is not used; TextProbe copies native raster pixels only
for preparation/comparison.

## Measurements

BenchmarkDotNet 0.15.8 ShortRun (three warmups/three measured iterations) measured CPU
pan plus two-pass culling/geometry preparation only, excluding rendering/presentation:
120 rectangles mean 2.612 us (StdDev 0.0163 us), 4096 mean 85.010 us (0.5565 us).
MemoryDiagnoser reported no managed allocation for that workload. These are bounded
CPU microbenchmarks, not frame time or display latency.

A separate 100-warmup/1000-operation Stopwatch probe, executed while verification and
AOT work was active, observed:

| Rectangles | p50 ms | p95 ms | p99 ms | Worst ms | Current-thread bytes/op |
|---|---:|---:|---:|---:|---:|
| 120 | 0.0300 | 0.0456 | 0.0585 | 0.0845 | 0 |
| 4096 | 0.1596 | 0.4895 | 0.7663 | 4.7996 | 0 |

The probe has a different warmup/tiering and contention protocol from BDN; do not
compare the figures as equivalent or infer a speedup. No GPU timings, presentation
latency, input-to-display latency or native font memory were measured in this slice.
The Avalonia draw operation, lease and SKPaint allocate; zero whole-frame allocation
is not achieved by the new host.

## Simulated review and dispositions

These are simulated source-review perspectives, not external expert participation.
Review identified and corrected controller-revision aliasing, unbounded retired pool
creation across detach and artificial selection edges from clipped fill bounds.
Each correction has a regression that failed before the fix. A follow-up review found
no new blocking source defect; a stale text traceability row was corrected. Review
did not rerun tests or qualify native compositor lifetime. The final combined run
also exposed process-wide Avalonia dispatcher initialization by older waveform tests;
native text coverage was moved into its own test project/process and rerun. This
is test isolation, not a claim that the framework supports concurrent UI owners.
See artifact logs for
actual execution, not review conclusions alone.

## Remaining M3 work, in order

1. Pin licensed deterministic font fixtures and demonstrate per-glyph masks, baseline
   placement and fidelity at multiple physical sizes before freezing a text contract.
2. Implement a bounded glyph cache/atlas with prepared-frame and GPU-completion-safe
   ownership, texture upload, ordering and loss/DPI invalidation; integrate real text
   labels into the public gallery and test warm rendering separately from cold shaping.
3. Retire reusable WebGPU desktop presentation integration risks; keep the working Skia
   baseline. Qualify copies, synchronization, multi-window and platform fallback honestly.
4. Complete box zoom/multi-selection, richer hit testing, axes labels, command/MCP
   exposure and representative input under background preparation load.
5. Measure actual input/display tracing, allocation behavior and compositor endurance
   on the intended hardware matrix. The original M3 4–6 engineer-week estimate remains
   a rough planning estimate, not elapsed effort or a completion commitment.
