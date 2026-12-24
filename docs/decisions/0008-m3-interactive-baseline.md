# ADR0008: Reusable interaction with a bounded Avalonia/Skia baseline

Status: accepted for the first M3 slice; full M3 remains open.
Date: 2026-12-04.

## Context and reuse

M2 supplies an offscreen renderer, not a desktop host. The decision experiments
remain historical code and do not form a reusable adapter. The current MIT PanAndZoom library transforms
UI content and targets a newer Avalonia major version; it does not supply the
required double-world scene queries or bounded immutable primitive publication.
Reuse Avalonia input, rendering leases and scaling notifications, and extract the
existing M2 Skia painter. Do not add a gesture framework or duplicate a shaper.
See the dated slice design for sources and the reuse assessment.

## Decision

Keep typed commands, immutable scene ownership, double-world visibility and history
in ViewportForge.Interaction, independent of Avalonia. One thin Avalonia control
routes native input to that handler and retains published physical geometry.

Use three lifetime-fixed CPU geometry buffers. Each retained generation captures
scaling. A saturated pool defers publication; detach drops producer ownership while
keeping the same pool for reattach. Explicit disposal is terminal. Include controller
identity in revision caches, because revisions are not globally unique.

Use a directly leased Skia canvas with local clipping for the working baseline.
It avoids framebuffer readback. This is not the final WebGPU presentation path or
a zero-allocation renderer: custom operations, leases and paint objects allocate.

## Consequences and open gates

The framework now has a reusable desktop entry point without tying Core to a UI.
Linear hit testing is deliberately bounded to 4096 rectangles; spatial indexes and
large-scene admission need separate qualification. Text/atlas, axes labels, box zoom,
multi-selection, richer selection/snapping, full command/MCP exposure and WebGPU
hosting remain M3 work. Startup scaling is not live monitor transition qualification.
Offscreen timings and command smoke do not establish display latency or 120 Hz.

Evidence: docs/verification/m3-slice-results.md. Simulated review findings are
recorded there with their dispositions. No external expert participation is implied.
