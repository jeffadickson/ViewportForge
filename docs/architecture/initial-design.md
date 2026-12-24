# M0/M1 design, provisional
The supplied mission is the specification. This execution implements feasibility
spikes, not M2-M7. Architecture remains provisional pending measured integration.

Approaches: (1) WebGPU + Avalonia external-image composition (leading production
candidate, interop is the largest risk); (2) native child surface (simpler ownership,
restricted overlays/clipping); (3) Skia custom draw (baseline and fallback).
Use the same shader-generated filled rectangles and equivalent Skia coordinates.
The experiment is deliberately not a production thick-line renderer.

Production direction: backend-independent datasets -> spatial/LOD selection ->
double/integer camera rebasing -> contiguous visible batches -> backend resources ->
native surface adapter. Text shaping/cache and interaction consume the same camera.
Single render owner; bounded preparation channels; immutable publication; generation
IDs discard stale results. Submission completion gates reuse/destruction. Never wait
for GPU while holding application state locks. Device loss invalidates a generation.
Persistent uploaded instance buffers are M2 work after surface feasibility.

Acceptance for M1: executable Skia and WebGPU paths, equivalent geometry, adapter
reporting, explicit cleanup, resize/DPI/input demonstration, recorded allocation and
submission/completion timing semantics. Full platform/interop acceptance remains open
until Windows and Linux runtime results exist. AOT must be built and run, not inferred.

Precision: preserve doubles and integer timestamps until camera-relative conversion.
A double cannot recover sub-ULP offsets at extreme origins; document representability.
High/low splitting is conditional on measured GPU errors. No absolute float casts.
Dafny candidate for M2: prove checked timestamp subtraction/rebasing cannot overflow;
VF-PREC-001. No Dafny proof or generated C# is claimed in these spikes.