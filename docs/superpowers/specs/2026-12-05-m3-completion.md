# M3 completion design

User explicitly requested continuing to completion on 2026-12-05. Continue the original
M3 deliverables through integration and acceptance, rather than ending at another slice.
Keep existing verified M2 behavior and historical evidence. No push/CI dispatch.

## Acceptance

Deliver reusable pan/zoom, box zoom, selection/multi-selection, hit testing, crosshair
and snapping commands; grids/origin axes plus meaningful numeric labels; shaped text
and bounded glyph caching with an actual WebGPU atlas/instanced draw path; public
interactive gallery and CPU/GPU instrumentation. Expose shared command metadata and
MCP tool discovery/invocation through the same typed handler. Run Windows/Linux,
Native AOT, CPU/native/GPU differential tests, coverage, properties and mutation.

M3 acceptance is bounded to the current copied rectangle scene (4096), pinned LGC
monochrome integer glyphs and fixed budgets. This does not close M4-M7, all Unicode,
large-CAD spatial indexing, the full hardware matrix, 120 Hz/input/display targets or
zero-copy. Those are not silently claimed. Desktop baseline remains Avalonia/Skia;
add GPU desktop presentation where executable integration is available. Record exact
platform paths rather than suggesting offscreen GPU times measure presentation.

## Reuse and architectural decisions

Reuse raw WebGpuBackend device/queue, completion callbacks, three upload regions and
resource rollback; do not duplicate device bootstrap or use finalizer-owned wrappers.
Reuse GlyphAtlas fixed cells and public Avalonia shaping; no shaper/packer. Ordered
DrawRange records preserve interleaving between geometry and text. Keep all Core/Text/
Interaction semantics independent of UI packages. Existing isolated feature checkout
is clean on feasibility/m0-m1; continue in place as previously authorized.

## GPU text contract (GPU worker owns)

Add immutable GlyphAtlasSnapshot in Text. GlyphAtlas.CreateSnapshot() copies the
published cells/metadata with the original AtlasId and Count; no writable array/span
escapes. Snapshot survives source disposal. TryCopyMask(entry,Span<byte>) and
TryCopyCell(index,Span<byte>) validate before writes; cell copy returns4096 padded
bytes. GetEntry(index) returns checked metadata; Capacity/Count/AtlasId read-only.
Copy only published cells, not unused capacity. No reset/eviction in this version.

Add unmanaged64-byte GlyphQuad (four Vector4 fields Geometry,Clip,Color,Parameters),
GlyphQuad.Create(GlyphEntry,float x,float y,Vector4 color,Vector4 clip); Parameters.X
is integer cell index. Dimensions match entry; same bounded physical/color/clip
conventions as Primitive, no absolute world floats. Text may reference Core for
primitive validation. Add ordered DrawRange(RenderBatchKind Kind,int First,int Count),
enum RenderBatchKind { Primitives, Glyphs }, in Rendering. Validate full sequence
before queue writes; allow at most256 ranges. Each range draws a batch, never one
GPU call per glyph.

WebGpuBackend.TryRender overload consumes ReadOnlySpan<Primitive>, GlyphAtlasSnapshot,
ReadOnlySpan<GlyphQuad>, ReadOnlySpan<DrawRange>, Vector4 clear,out FrameTicket.
Existing TryRender unchanged. One1024-square R8Unorm texture, 16x16 cells64-square,
transparent1px border; nearest/clamp sampling. Persistent bounded triple-region glyph
vertices. Validate index and dimensions against snapshot before writes. Append cells
only, upload each newly published cell once; old cells never change. Replacing AtlasId
requires no in-flight reservations (Busy otherwise), and fully uploads the replacement.
An older same-ID snapshot may draw its original cells after newer append uploads.
Snapshots are produced only by the cache, not arbitrary mutable caller arrays.

Glyph shader uses integer physical positions, exact half-open per-instance clips,
coverage*straight-color-alpha then premultiplied source-over. Preserve supplied draw
range order. Resize stages both pipelines atomically; device loss invalidates atlas
residency and new backend reuploads. Reuse FrameScheduler and fault seams. Dispose
owned texture/view/sampler/bind groups/pipelines/buffers. No normal framebuffer readback.

## Shaping/export (root owns)

Extend SkiaTextFrame shared immutable data with snapshot plus entry metadata. Add
AtlasSnapshot property and TryWriteGlyphs(Span<GlyphQuad>,Vector4 color,Vector4 clip,
float originX,float originY,out int count), complete write or untouched failure.
Whitespace omits quads but retains advance. The Avalonia provider caches its latest
snapshot by Count and attaches it to each successful frame; old frames retain old
immutable snapshots. Native bitmap and mask export remain independent of producer
lifetime. GPU upload/draw use exported data without depending on Avalonia objects.

## Interaction/commands (interaction worker owns)

Extend existing typed ViewportCommand compatibly with optional End position. Add
BoxZoom, BoxSelect, ToggleSelect, MoveCursor, SnapCursor and ClearCursor; stable
identifiers. Keep bounded32-state history, selection masks for4096 items, no per-command
managed allocations after construction. Box coordinates physical; failed/degenerate/
nonfinite boxes preserve state/history. Fit a box with preserved aspect; selection
uses half-open world intersection, toggle topmost hit, SelectedId remains primary.
Expose selected IDs via caller span (complete or untouched). Cursor state not in
undo history; drawing crosshair clipped. Snapping uses nearest visible rectangle
corner within12 physical pixels with deterministic tie order; otherwise unchanged
position. History captures all selection state; resize/cursor not undoable. Grid,
selection and axes remain bounded. Preserve prior command ordinal values.

Add command JSON adapter under Interaction using System.Text.Json (source generation
or manual JsonDocument/Utf8JsonWriter, no reflection). Stable list of tool schemas,
validated named arguments, typed result state, undo semantics, no interactive dialogs.
Root hosts MCP transport/UI marshalling; adapter dispatches only controller.Execute.

## Integration, verification and limits

Root wires input gestures, keyboard, drag boxes, cursor and selection; data readouts
and labels use invariant formatting/double origins. Root supplies MCP stdio transport
with bounded requests and explicit errors, native owner dispatch. Research current
primary protocol/SDK capabilities before choosing the adapter, and document reuse.
Run representative normal-entry smoke, actual captures (check extents), resource
retirement/capacity/loss tests and physical-GPU opt-in differential images. Native
text dispatcher stays isolated; no false native-mutation kills from reused startup.

GPU resources remain append-only/no eviction in M3 v1: explicit capacity, not an
unbounded cache. Completion-aware reuse before cell eviction is a later extension,
not needed to prove safety when no cell is overwritten. Font sizes/DPI create new
keys and may exhaust capacity explicitly. Actual monitor transitions/device loss
and unsupported platform cases must have honest statuses and workstation commands.
