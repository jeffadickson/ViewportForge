# ADR0009: Bounded CPU glyph masks and retained Skia annotations

Status: accepted for the bounded M3 CPU/native baseline; GPU text remains open.
Date: 2026-12-05. Supersedes none of ADR0007/0008's GPU ownership/presentation limits.

## Context and reuse

TextProbe established extraction fidelity with installed fonts but no reproducible
font, per-glyph cache or public viewport consumer. Reuse pinned Avalonia 11.3.23
TextLayout/GlyphRun, HarfBuzzSharp and SkiaSharp 2.88.9. Avoid a new shaper, packer,
allocator, native font runtime or reflection-based private face access.

Select unmodified Noto Sans 2.015 regular hinted TTF from the upstream release.
Its precise OFL notice, annotated tag, dereferenced source commit and hashes are
recorded with the asset. Only the pinned LGC face is admitted; fallback and missing
glyphs return explicit outcomes. The older installed-font proof remains historical.

## Decision

ViewportForge.Text owns a fixed, append-only cache of 1..256 padded 64-square alpha
cells. Built-in Dictionary performs bounded lookup; callers receive checked entry
metadata and compact copies, never an internal storage span. Duplicate keys retain
original masks. Capacity returns failure; there is no eviction or reset. This avoids
reuse races before completion-aware GPU atlas residency exists.

AvaloniaGlyphCache performs bounded shaping/rasterization on its creating thread.
It uses actual pinned glyph faces and integer physical baseline placement. Explicit
TextRenderingMode.Antialias produces reusable grayscale masks: default subpixel
rasterization failed an integer-translation comparison in the working prototype.
GlyphOffset.Y follows the positive convention in the pinned Skia GlyphRunImpl.

SkiaTextFrame wrappers independently retain immutable white mask images and positions.
The provider, viewport publication and each custom draw operation own separate
references. Provider disposal stops preparation; final consumers retire image creation
references. Native-image pixel payload is logical ownership accounting, not a proof
that host/driver caches have returned memory to the OS. Failed labels may leave
valid cache entries resident, but never publish partial text.

## Consequences and acceptance boundary

The public Skia viewport now displays a pinned engineering annotation and reuses
its masks on warm preparations. DrawImage dispatches one image per glyph in this
baseline; it is not instanced GPU text or an allocation-free whole render loop.
Grayscale integer placement intentionally differs from default fractional/LCD host
text. Masks are compared with direct integer-positioned grayscale host glyphs,
not advertised as independent Unicode conformance or cross-platform pixel identity.

GPU texture layout, uploads, batching, text/geometry compositing order, completion-
safe eviction, loss/DPI invalidation, richer fonts/color/vertical text and actual
presentation latency remain later gates. Reusing these CPU masks does not qualify
WebGPU synchronization. Full M3 remains open. See verification/m3-glyph-results.md.
