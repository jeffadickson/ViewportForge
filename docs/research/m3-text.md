# M3 text reuse and bounded atlas research

Research date: 2026-12-04. This document records source inspection and a proposed
acceptance sequence, not executed text qualification. The companion
[feasibility specification](../superpowers/specs/2026-12-04-m3-text-feasibility.md)
defines the current experiment. Production atlas implementation and acceptance
remain separate work under Draft requirement VF-TEXT-001 in
[the StrictDoc baseline](../requirements/viewportforge.sdoc). This research does
not change its acceptance status.

## Reuse decision and pinned dependencies

Retain .NET 10, Avalonia 11.3.23, SkiaSharp 2.88.9, HarfBuzzSharp 8.3.1.1 and
WebGPUSharp 0.5.8. The existing Avalonia package lock already resolves those text
dependencies. Do not introduce a new shaper, SkiaSharp.HarfBuzz package, FreeType
wrapper or Rust ABI for the first text slice.

| Candidate | Concrete fit and gap | Decision |
|---|---|---|
| Avalonia TextLayout/TextFormatter | Already integrates bidi processing, fallback/run segmentation, shaping and layout. Requires initialized platform services; its face abstractions must remain outside Core. | Preferred initial adapter. |
| Avalonia TextShaper.Current.ShapeText | Public access to existing HarfBuzz shaping for a specified face, direction and culture. Does not replace paragraph segmentation/fallback orchestration. | Use only for already qualified runs, not arbitrary-label replacement of TextLayout. |
| Direct HarfBuzzSharp or SkiaSharp.HarfBuzz | Reuses shaping but leaves more segmentation, bidi and font selection glue to this project. No demonstrated missing capability justifies duplication. | Defer. |
| New custom shaper | Reimplements complex Unicode/font behavior without an established unmet requirement. | Reject. |
| glyphon/cosmic-text | Existing Rust text stacks noted in survey.md; wrapping adds another runtime/ABI and font identity boundary. No executable .NET/AOT qualification here. | Not selected for this bounded host-backed slice. |

Primary pinned evidence:

- [Avalonia HarfBuzz package versions](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/build/HarfBuzzSharp.props).
- [Avalonia Skia project and dependency imports](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Skia/Avalonia.Skia/Avalonia.Skia.csproj).
- [TextFormatterImpl bidi processing and shaping orchestration](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Avalonia.Base/Media/TextFormatting/TextFormatterImpl.cs).
- [Avalonia Skia HarfBuzz implementation](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Skia/Avalonia.Skia/TextShaperImpl.cs).
- [HarfBuzz responsibilities and exclusions](https://harfbuzz.github.io/what-harfbuzz-doesnt-do.html): bidi, run segmentation and line breaking remain caller responsibilities.
- [WebGPUSharp 0.5.8 package](https://www.nuget.org/packages/WebGPUSharp/0.5.8): raw handles and safe wrappers have different ownership; retain the existing raw-handle backend convention.

No source or font files were copied during this research. Existing wrapper/native
licenses and release-notice obligations remain in attribution-manifest.md.

## Public API route for the feasibility experiment

Create bounded TextLayout instances and inspect TextLines, then TextLine.TextRuns,
then ShapedTextRun.GlyphRun. Preserve the final run order, actual fallback face,
glyph IDs, clusters, advances, offsets and baseline positioning. Copy immutable
output before disposing the layout; never let a prepared frame borrow a disposed
ShapedBuffer. A character is not necessarily a glyph, and a cluster is not a
single UTF-16 unit.

Public source references:

- [TextLayout constructors, TextLines and Dispose](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Avalonia.Base/Media/TextFormatting/TextLayout.cs).
- [TextLine public runs/baseline/Start](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Avalonia.Base/Media/TextFormatting/TextLine.cs).
- [TextLineImpl.Draw placement conventions](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Avalonia.Base/Media/TextFormatting/TextLineImpl.cs).
- [ShapedTextRun.GlyphRun and disposal](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Avalonia.Base/Media/TextFormatting/ShapedTextRun.cs).
- [GlyphRun actual face, glyph information and baseline](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Avalonia.Base/Media/GlyphRun.cs).
- [IGlyphTypeface metrics and font-table access](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Avalonia.Base/Media/IGlyphTypeface.cs): public but marked Unstable. Contain this version-sensitive dependency in the adapter.

For ordinary baseline alignment, the host line draw places runs from line Start,
advances by drawable-run width and offsets each run by line baseline minus run
baseline. Match the pinned host rather than guessing RTL glyph order from string
indices. Unsupported inline objects, decorations or alternate baseline modes
should receive explicit outcomes in a constrained first contract.

Rasterize glyph tiles using public RenderTargetBitmap.CreateDrawingContext,
DrawingContext.DrawGlyphRun and Bitmap.CopyPixels. This retains the exact selected
face without extracting an internal SKTypeface or resolving a family name again.
Mask copying is glyph preparation on cache misses, not per-frame framebuffer
readback. Whether the resulting alpha coverage, bearings and subpixel placement
match direct host drawing is an executable acceptance question.

- [RenderTargetBitmap drawing contexts](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Avalonia.Base/Media/Imaging/RenderTargetBitmap.cs).
- [Bitmap pixel-copy implementation](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Avalonia.Base/Media/Imaging/Bitmap.cs).

Keep layout/font/raster objects on their designated owner thread. The experiment
should initialize the same native Avalonia platform as InteractiveGallery. Its
system-font dependence makes glyph output platform-dependent. It is not a portable
font fixture or proof of independent Unicode conformance.

## Proposed production boundary

Do not add Avalonia types to Core or change the existing 64-byte Primitive wire
contract to smuggle text fields into it. A later reviewed contract should introduce
separate immutable shaped-label/glyph data and bounded text batches. A font token
must identify a retained actual face and generation, not just its family name.
Keep host shaping/rasterization in an adapter; keep atlas residency, upload and draw
ownership with the rendering backend. A standalone non-Avalonia text provider is
a separate requirement, not supplied by this recommendation.

The smallest useful atlas trial uses fixed cells and pages, avoiding a custom
rectangle packer. One candidate budget is four 1024-square R8Unorm pages with
64-square cells: 4 MiB GPU payload and at most 1024 glyph entries. These are proposed
trial limits, not qualified defaults. Count CPU mask buffers, metadata, prepared
frame references, staging and native host caches separately. Reject oversized
glyphs explicitly; never silently crop them to fit a cell.

Cache keys need actual face identity/generation, glyph ID, physical raster size,
rendering mode, and any supported subpixel phase. Integer physical placement is a
simpler first convention. DPI changes create different entries; include font
variations/style simulation in identity if supported. Font size and total input,
glyph, mask and upload counts require explicit bounds and validation.

Use transparent tile padding and prevent filtering from sampling neighboring
cells. For a monochrome mask, sample coverage, multiply label alpha by coverage,
and premultiply RGB before source-over blending. Verify grayscale versus LCD
coverage behavior rather than assuming a host setting. Color emoji, SVG/COLR
fonts, vertical text and arbitrary affine text transforms require support or
structured unsupported outcomes; they are not implicitly qualified by HarfBuzz.

## Production acceptance roadmap, separate from TextProbe

1. **Host fidelity gate.** Execute the bounded public-API extraction/raster proof;
   compare visual ordering, clusters, advances, baselines, ink bounds and pixels
   with direct pinned-host drawing. Establish independent analytical expectations
   for simple numeric labels. Preserve evidence and exact dependency/source hashes.
   Passing host comparisons establishes adapter fidelity, not independent Unicode
   implementation conformance.
2. **Contract and provenance gate.** Define reviewed typed text/font results,
   physical/DIP conventions, clipping, supported scripts/formats, capacity and
   missing-glyph behavior. Maintain real StrictDoc traceability. Pin licensed font
   fixtures, file hashes and notices; do not base deterministic acceptance on
   whichever fonts happen to be installed.
3. **CPU cache gate.** Implement bounded admission and glyph raster storage,
   immutable prepared-frame references, failure atomicity, DPI invalidation and
   explicit unsupported/oversized outcomes. Exercise malformed UTF-16, missing
   glyphs, empty labels, huge sizes and exhausted capacity. Keep failed input from
   partially publishing a frame.
4. **GPU atlas gate.** Add owned texture/view/sampler/bind groups, texture uploads,
   persistent bounded glyph vertices and a glyph shader to the existing raw backend.
   Validate actual pinned native upload signatures by compiling and executing;
   web API availability alone is not native ABI qualification. Preserve scene
   insertion/compositing order across text and geometry. Match clipping and
   premultiplied output through reference images and opt-in GPU tests.
5. **Lifetime/backpressure gate.** Pin atlas entries for both prepared unpublished
   frames and submitted work. Overwrite/evict only after all CPU references and the
   last GPU completion ticket retire. Cover delayed completion, three-region
   saturation, cancellation, resize, detach, device loss, failed uploads and
   disposal. Return Busy/CapacityExceeded or defer the new frame while retaining
   the last complete publication; do not grow an unbounded missing-glyph queue.
   Device-generation changes invalidate residency and require re-upload. Do not
   destroy live native borrowers merely because application tracking was cleared.
6. **Platform/performance gate.** Run Windows/Linux and dedicated-RID Native AOT
   builds, using separate AOT lock paths and normal locked restore afterward.
   Measure cold shaping/rasterization, warm frame preparation, miss uploads and
   GPU submission/completion separately; presentation needs independent evidence.
   Record coverage, relevant seeded properties/fuzzing/mutation, native-cache
   limitations, allocation scope and retained-memory/resource counts. Actual
   compositor/DPI-transition execution remains distinct from headless tests.

The [WebGPU texture-upload contract](https://www.w3.org/TR/webgpu/#dom-gpuqueue-writetexture)
supports the intended upload model; use the matching pinned native descriptors,
format, usage and row-layout rules. Queue order does not authorize overwriting an
atlas region referenced by a prepared frame that has not yet been submitted.

Representative fixtures should include engineering labels such as minus sign,
micro sign, Greek omega/delta, degree signs and superscripts; combining e plus
acute; ligatures; Arabic joining/diacritics; mixed Hebrew/Latin/digits; Devanagari;
supplementary-plane characters; and documented missing/color-glyph outcomes.
Test clipped overhangs, negative bearings and multiple DPI values. Do not assume
equal glyph counts for equivalent Unicode spellings.

## Font provenance and remaining limits

Noto Latin/Greek/Cyrillic and Arabic are candidate deterministic fixtures under
OFL-1.1, subject to selection and audit of the exact files and revisions:

- [Noto Latin/Greek/Cyrillic license](https://raw.githubusercontent.com/notofonts/latin-greek-cyrillic/main/OFL.txt).
- [Noto Arabic license](https://raw.githubusercontent.com/notofonts/arabic/main/OFL.txt).

Record each font path, source revision/release, author, hash, license, notices and
redistribution conditions in attribution-manifest.md. Retain original names unless
the applicable license permits the chosen modification/renaming. Do not copy or
redistribute Windows system fonts by assumption. Add additional script fonts only
after exact-file provenance review. Update the current statement that no fonts
are vendored if fixtures are introduced.

A bounded project atlas does not establish bounded total native Skia/HarfBuzz/font
memory. Host font fallback and caches remain opaque/unmeasured until separately
qualified. Existing AOT success for other project slices does not qualify this text
path. This is several reviewable integration/verification slices, not one label
drawing patch; no measured schedule or production-completion claim follows from
this source research.

## Executed continuation: 2026-12-05

The public CPU mask cache and retained Skia annotation path now exist under
ADR0009. See verification/m3-glyph-results.md for actual scope. The pinned Noto Sans
2.015 fixture replaces system-font dependence for the reusable provider only.
The historical TextProbe retains its installed-font comparisons.

The per-glyph experiment rejected default subpixel text masks because translating
an otherwise identical glyph changed coverage. Public RenderOptions with explicit
TextRenderingMode.Antialias produces reusable grayscale coverage for the qualified
integer-baseline fixtures. GlyphOffset.Y is used positively, matching the pinned
[Skia GlyphRunImpl](https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.23/src/Skia/Avalonia.Skia/GlyphRunImpl.cs).
Native ink bounds are read from the scoped GlyphRun rather than creating an
unowned Geometry path. New runtime dependencies were unnecessary.

This implements the CPU cache gate with append-only admission, not completion-aware
GPU eviction. The proposed multi-page R8 GPU atlas remains unimplemented. Color,
vertical text, installed fallback, fractional/LCD phase keys and full Unicode
conformance remain outside this first pinned monochrome provider.
