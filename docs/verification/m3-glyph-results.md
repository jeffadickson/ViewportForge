# M3 bounded glyph cache and viewport text evidence

M3 remains open. This continuation implements a UI-independent CPU mask cache,
pinned font provenance, retained native text frames and a working Skia annotation
in the public gallery. It does not implement the WebGPU glyph texture/pipeline,
GPU eviction, full text/axes layout or complete interactive viewport acceptance.

Run: m3-text-20261205-065931, 2026-12-05. Base: ba6c7ff.
Implementation: d601e3e (CPU cache), a5c1bbc (native adapter and viewport). Exact source, test, native
binary/report hashes and counts are in m3-glyph-evidence.json. Bulk artifacts use
CODEX_ARTIFACT_ROOT or E:/Artifacts, ViewportForge/windows-x64/<run>. See
[ADR0009](../decisions/0009-bounded-glyph-cache.md),
[design](../superpowers/specs/2026-12-05-m3-glyph-cache.md) and
[reproduction](m3-glyph-reproduction.md). No push or remote CI run was performed.

## Delivered vertical slice

- ViewportForge.Text references no Avalonia/Skia package. GlyphAtlas owns fixed
  64-square alpha cells (capacity 1..256), a bounded standard Dictionary and checked
  immutable entry metadata. Duplicate keys never overwrite; saturation and malformed
  requests preserve published entries. Copy requests reject foreign/altered tokens
  and short destinations before writing. No internal storage span escapes.
- AvaloniaGlyphCache reuses the pinned public TextLayout/GlyphRun and bitmap APIs.
  UTF-16 limit 1024, glyph limit 4096, integer physical em size 1..64. Ink must fit 62x62
  with transparent padding. Missing/fallback glyphs and unsupported ink sizes have
  explicit outcomes; default installed fonts are not silently substituted.
- SkiaTextFrame owns independent retained wrappers over immutable positions/images.
  Provider disposal stops preparation; final readers release native image creation
  references. EngineeringViewport publication and custom operations each retain
  their own wrapper. The control enforces UI-thread disposal before changing state.
- InteractiveGallery displays a fixed physical white engineering annotation using
  Noto Sans 2.015. The normal leased-canvas path performs no framebuffer readback.
  Glyph masks are prepared only on misses. This Skia baseline still dispatches an
  image per glyph; GPU instancing and zero-allocation whole frames remain open.

Source and fixture bytes are reproducible. Native font rasterization may differ
across platforms: deterministic font selection is not a claim of identical output
pixels between Windows and Linux.

## Actual verification

Windows: .NET SDK 10.0.404/runtime 10.0.15; i5-10505; Windows 11 10.0.26300.10075.
Linux: WSL Ubuntu 24.04, same SDK/runtime, native Linux source/build directory and X11.
Linux UI/composition is not physical Linux GPU qualification. No new physical GPU
qualification was run; native desktop opt-in and physical-GPU test opt-in are separate.

| Executed scope | Passed | Failed | Skipped |
|---|---:|---:|---:|
| Windows solution, six test assemblies | 201 | 0 | 17 |
| Linux pure glyph-cache tests | 21 | 0 | 0 |
| Linux isolated native TextTests | 3 | 0 | 0 |

The Windows total includes GlyphTests 21, RenderingTests 43/10 skipped, EngineeringTests 13,
InteractionTests 44, TextTests 3 and ExperimentTests 77/7 skipped. TextTests has one native
fact containing the existing extraction proof and grouped glyph assertions; fixture
comparisons are not falsely counted as separate xUnit tests. The native group tests
font SHA/OFL, engineering/combining glyphs, malformed/null/length/size/missing input,
empty text, integer host alpha comparison, warm hits after full-cache rejection,
retained drawing after provider/caller disposal, final pixel-payload retirement,
control publication leases, cross-thread immutable drawing, white RGB, NaN rejection
without canvas changes, clipping and wrong-thread provider/control mutation.

Windows and Linux Native AOT gallery publishes and native smoke passed with separate
RID lock profiles. Subsequent normal --locked-mode restores passed. No publish warning
was observed. Published Assets/Fonts/OFL.txt matched the vendored notice bytes on both
platforms. Native binaries remain bulk artifacts, with hashes recorded in evidence.

Normal entry-point smoke on both platforms reported 14 cached glyphs, 14 cold native
rasterizations and zero new rasterizations over 32 warm label preparations. Native
annotation draw operations advanced with the viewport; those counters are not display
completion, pixel coverage, input latency or GPU timestamp measurements. Windows owned
image-pixel payload was 8876 bytes; Linux 8944 bytes for this label. CPU mask payload is
1,048,576 bytes at default capacity 256, plus bounded metadata and native image payload.
Each cached image is at most 62x62x4 bytes (total maximum 3,936,256 pixel bytes). Native
host caches, GPU copies/caches, allocator overhead and actual OS reclamation remain
unmeasured. Final application pixel-payload counter zero means references retired,
not that all native/driver memory was proven reclaimed.

## Raster correctness and visual inspection

The first native per-glyph oracle failed despite equal ink bounds: default subpixel
text coverage varied with translated baseline. Selecting public
TextRenderingMode.Antialias for scratch and reference glyphs produced reusable
grayscale masks. Pinned GlyphRunImpl uses the positive Y-offset convention; an
initial contrary assumption was corrected before acceptance. Comparisons use direct
host glyphs at the same integer physical baseline, not fractional/LCD whole-label
output or an independent Unicode implementation.

Nine grayscale comparisons in the native assertion group cover individual engineering
symbols, combining text and a full label (including repeated full-label comparison).
Existing TextProbe also repeats its seven historical installed-font fixtures. The new
font is embedded and SHA-checked, so cache tests do not depend on installed fallback.

An actual Linux capture at 1.5 startup scaling was inspected. The first tall window
reported 1159 physical client pixels but produced a1115-pixel-high capture; a diagnostic
marker/canvas trace proved the footer lay below that captured extent. A smaller window
produced a979-pixel capture matching its client height, and the annotation was visible.
The temporary marker was removed, footer ink padding increased, and a fresh marker-free
capture verified the normal native path. This is capture qualification, not proof of
all native window extents, live monitor DPI transitions or compositor race behavior.

![Pinned native engineering annotation at 150% startup scaling](images/m3-glyph-linux-150.png)

## Coverage, properties and mutation

Coverlet 6.0.4. Pure GlyphTests cover 62/62 cache lines (100%) and 55/56 branches (98.21%).
The uncovered guard is process incarnation exhaustion. Native TextTests cover
AvaloniaGlyphCache 97.77% lines/79.71% branches, SkiaTextFrame 100%/100%, and
GlyphImageOwner 100%/87.5%. EngineeringViewport native-test coverage is only 24.13%
lines/15.27% branches; normal gallery drawing/capture is not silently added to this
instrumented coverage. Raw per-scope reports/hashes are recorded separately; overlapping
module scopes are not averaged or presented as one global metric.

CsCheck 5.0.1 seeds 5646120504101 and 5646120504102, 1,000 cases each. Synthetic masks use
an independent compact-byte oracle, all boundary dimensions, last slot/full 256-cell
storage, altered/foreign entries and untouched sentinels. Parallel.For duplicate/read
checks exercised 1,000 accesses. The warmed lookup/copy/duplicate test measured zero
current-thread managed bytes over 10,000 iterations; it is not a whole-frame allocation
claim. Native malformed-UTF-16 admission also ran seed 5646120504103, 1,000 cases with
one worker to preserve the provider owner thread. Oversized vertical-bar ink at
64 pixels was rejected without cache publication. The historical text UTF-16 fuzz
retains seed 5646120403101 with 10,000 cases. No minimized
counterexample arose in the final finite campaigns; there is no formal proof claim.

Stryker.NET 5.2.0, two workers, CPU GlyphAtlas only: final 93.68%; 89 killed, 4 survived,
2 no coverage, 7 compile errors, 14 ignored; no timeouts. Initial 92.63% exposed a meaningful
full-capacity forged-index boundary survivor. Adding that case killed it in the rerun.
Remaining survivors concern checked arithmetic already bounded by validated inputs and
the unsupported incarnation-exhaustion boundary; that classification is source reasoning,
not formal equivalence proof. Original normal test outputs were rebuilt afterward.

Native glyph-frame mutation was not run: its one-process native dispatcher cannot be
reinitialized per mutant in a reused test host without producing misleading failures.
It needs persistent native fixture/process isolation before this scope can be claimed.
Native allocation-fault injection, driver loss, prolonged compositor retirement and
concurrent custom-operation Render/Dispose stress remain unqualified.

## Microbenchmark boundary

BenchmarkDotNet 0.15.8 ShortRun (3 warmups/3 measured iterations), CPU warm lookup plus
compact alpha copy into reused storage, excluding shaping/rasterization/rendering/GPU:

| Compact mask | Mean | StdDev | Measured managed allocation |
|---|---:|---:|---:|
| 8x8 | 57.26 ns | 0.131 ns | 0 B/op |
| 62x62 | 239.90 ns | 2.677 ns | 0 B/op |

These are microbenchmarks, not frame percentiles or presentation latency. Cold label
preparation allocates and executes on its creating thread (UI in this sample). Warm
preparation still shapes/copies frame data; warm rendering reuses immutable masks.
Interactive latency under uncached labels/background preparation and zero-allocation
whole rendering remain open. No speedup against an equivalent uncached normal viewport
was measured; warm raster-count preservation is the executed reuse evidence.

## Review and remaining M3 gates

Simulated read-only design/source reviews found no remaining important resource defect;
this is not external expert participation. Review prompted warm-at-capacity and final
image retirement assertions, clarification of white image paint semantics, and a
supported process-lifetime statement for incarnation IDs. Root review added null-image
failure checking/lexical cleanup and UI-thread disposal. The latter regression failed
before its guard and passed afterward. Native test infrastructure now preserves the
actual failing native assertion rather than only returning exit 1.

Tests exercise a control publication lease before compositor recording and independent
reader drawing; the native capture exercises the real custom operation. They do not
prove delayed or concurrent compositor-operation retirement races. The adapter relies
on Avalonia's operation lifecycle; that assumption remains an endurance/stress gate.

Next: backend-independent glyph batch/mask ownership, WebGPU texture/view/sampler/upload
and ordered instancing, CPU/GPU differential images, completion-safe eviction and loss/
DPI invalidation. Multi-font/color/vertical/fractional text, axes-label layout, richer
selection and command/MCP exposure remain open. M2's bounded offscreen acceptance stands;
M3 is not complete and no 120 Hz/input-to-display target is newly qualified.
