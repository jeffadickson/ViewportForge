# First M3 interactive viewport slice

Continue the approved roadmap from completed M2 with a reusable UI-independent
interaction controller, native Avalonia/Skia adapter and interactive gallery.
This slice does not close M3. WebGPU presentation, text shaping and glyph atlas,
MCP dispatch, multi-selection and latency qualification remain open.

## Reuse decision

On 2026-12-04, the reuse review found no qualified engineering viewport. PanAndZoom is MIT, maintained (pushed 2026-11-24), but its
current README targets Avalonia 12.2.0; this project pins 11.3.23. It supplies UI
transforms rather than double-world scene queries and bounded primitive ownership.
Use existing Avalonia input/custom drawing and the M2 Skia painter. No third-party
source is copied or new gesture framework added. No GUI repository changes.
Primary source: https://github.com/wieslawsoltes/PanAndZoom

## Interaction contract

`ViewportForge.Interaction` references Core and Rendering only. A copied immutable
scene contains at most 4096 double-world rectangles with unique nonnegative IDs.
`ViewportCommand` routes Pan, Zoom, Select, Reset, Undo, Redo and Resize through
one deterministic controller. Positions and sizes use physical pixels; zoom takes
a positive factor. Resize accepts integer dimensions from zero through 8192.
Stable command metadata is exposed; a full command/MCP registry remains open.

History retains 32 camera/selection states. Resize is not undoable. Reset restores
the initial camera and clears selection. Invalid commands preserve state/history;
no-op success does not create history. Mutable operations require the owner thread.
Geometry is prepared on consumer request, with double visibility/clipping before
float conversion. Nice 1/2/5 grids and origin axes are bounded. Reverse paint-order,
half-open hit testing scans the bounded scene; this does not qualify a large CAD
spatial index. Selection displays original scene edges, independently clipped.

## Adapter and ownership

`EngineeringViewport` uses pinned Avalonia 11.3.23. Middle/right drag pans, wheel
zooms at the cursor, left click selects, R resets, and Ctrl+Z/Y undo/redo. DIP input
is converted to physical pixels and dispatched through the same typed handler.
Status notifications are coalesced and posted outside rendering. Size and DPI
changes prepare physical geometry; scaling travels with the immutable publication.

Exactly three managed arrays of 8192 primitives serve the lifetime of a control,
including detach/reattach. A UI producer writes only free slots; compositor draw
operations retain immutable generations. Saturation preserves the last complete
frame and scaling. Borrower release allows a coalesced retry. Detach releases
publication; explicit Dispose is terminal and never invalidates live borrowers.
The public pool cache includes controller identity, local revision and scaling.

A shared Skia painter draws directly into the leased canvas with an explicit local
clip. There is no CPU framebuffer roundtrip. This baseline allocates draw-operation,
lease and paint objects; it does not meet a zero-allocation M3 render-loop target.
The M2 offscreen WebGPU contract is unchanged.

## Verification scope

InteractiveGallery uses a world origin of 1e12, buttons and status readouts.
`--smoke` drives typed operations, checks cursor anchoring, selection/history,
resize and frame progress, then closes and disposes. It does not simulate pointer
routing or measure display latency. Run Windows and Linux smoke, inspect an actual
Linux capture at 1.5 startup scaling, and publish Native AOT with separate RID locks.
Tests challenge malformed inputs, numerical bounds, independent hit oracles,
immutable frames, saturation, retirement, identity and canvas clipping. Record
coverage, reproducible CsCheck seeds and Stryker results without overstating scope.

Dafny candidate considered: bounded history cursor invariants. Seeded tests are
used for this trial; no formal-verification claim is made.
