# Waveform frame preparation implementation plan

> For agentic workers: use superpowers:executing-plans for this approved continuation.

Goal: eliminate data reduction/uploads for cursor-only input, coalesce camera preparation,
and bound immutable CPU frame geometry ownership without claiming full M2 completion.

Architecture: retain the independent model and existing raw backend. WaveformScene owns
current input state, dirty flags, and three fixed-capacity geometry slots rented once
from a private bounded BCL ArrayPool. Publication is immutable while retained by Skia.
Camera commands apply immediately; TryPrepareFrame derives the latest complete frame.
Cursor overlays have separate revisions and GPU buffer ranges. Busy slots defer a whole
frame without mixing camera generations; release notifications schedule a coalesced retry.
No new package dependency or general allocator/queue is needed. GPU frames in flight,
copy profiling, device-loss recovery and production contracts remain later M2 gates.

Spec: existing decision-results.md, ADR0005 and this continuation of the user's approved
M2 resource/performance direction. All source remains experimental. Core has no UI deps.

- [x] Record a before benchmark: cursor command plus frame preparation, same1M/10M data.
- [x] Write failing tests for cursor query independence, burst preparation, malformed-input
      atomicity, immutable frame leases, bounded saturation/retry and deferred retirement.
- [x] Implement bounded geometry ownership and split scene data/overlay publications.
- [x] Wire Skia lease disposal, UI notification coalescing, native partial buffer uploads
      and explicit draw ranges; preserve existing reference tests and smoke entry points.
- [x] Run unit/property/negative/concurrency tests, coverage and CPU-only scene mutation.
- [x] Measure the same benchmark and normal demo counters; exercise Windows/Linux and AOT
      where available. Name actual timing boundaries and hardware/software scope.
- [x] Update StrictDoc, traceability, reproduction and evidence; simulated independent
      review; verified local commits. No push/CI dispatch.

Dafny candidate: prove three-slot reference retirement and the implicit-clock lower-bound
loop's shrinking interval. Neither is selected for generated production code in this
bounded change; first check installed tooling and keep proof scope explicit.
