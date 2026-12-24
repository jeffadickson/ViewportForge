# M3 text extraction and raster feasibility slice

The user authorized continuing M3 on 2026-12-04. Before defining a production text
contract, demonstrate reuse of the pinned Avalonia 11.3.23 shaping/fallback stack.
This is a bounded experiment, not a replacement shaper or finished GPU glyph atlas.

Use TextLayout/TextFormatter and public ShapedTextRun/GlyphRun APIs; preserve visual
ordering, clusters, advances and actual fallback font identity. Use public drawing
and bitmap pixel-copy APIs for glyph-mask preparation only, not per-frame framebuffer
readback. Avoid reflection and internal native-handle extraction. Inspect pinned
source/XML and compile actual APIs. No new font/shaping package is warranted.

An independent executable in experiments/TextProbe should initialize the same native
Avalonia platform as InteractiveGallery. A --smoke run shall test numeric engineering
labels, combining marks, Arabic, mixed bidi and malformed/empty/oversized strings.
Bound input to 1024 UTF-16 units and extracted output to 4096 glyphs; malformed UTF-16
is rejected explicitly before invoking host shaping. Missing glyphs are reported,
not silently presented as qualified fallback. Record glyph count, clusters, advances,
actual typefaces, native raster preparation and cleanup. Preserve failed-input state.

Demonstrate bounded raster storage (one fixed image budget or a bounded cell cache)
with no new custom packer. Report unsupported glyph size/color/vertical formats.
Compare extraction/raster output to direct pinned-host drawing where feasible; this
is adapter fidelity, not independent Unicode conformance. No arbitrary font binaries
may be copied from the system or redistributed. Initially use installed platform
fonts and name their nondeterminism; deterministic licensed fixtures follow separately.

Windows/Linux/AOT execution and public API compatibility must be measured before
selecting a production contract. Keep Core free of Avalonia types. A future production
atlas needs prepared-frame and GPU completion ownership, generation-safe eviction,
DPI-keyed entries, bounded admission, texture upload and draw ordering. This experiment
does not qualify those gates or bounded total native font memory.

Primary evidence: Avalonia 11.3.23 TextLayout.cs, TextFormatterImpl.cs,
ShapedTextRun.cs, RenderTargetBitmap.cs and IGlyphTypeface.cs; HarfBuzz documentation
explicitly leaves bidi/line-breaking/segmentation to the caller. The existing pinned
HarfBuzzSharp 8.3.1.1 dependency is reused. See upcoming docs/research/m3-text.md.
