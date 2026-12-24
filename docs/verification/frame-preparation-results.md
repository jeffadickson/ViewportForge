# Bounded waveform frame preparation

This is an experimental M2 continuation of ADR-0005, not completion of M2/M3.
Run ID: `frame-preparation-20261204-020727`, 2026-12-04. Base source: `2f1cd28`.
Raw logs, coverage, mutation reports, binaries and Linux snapshot evidence are retained
under the run-specific artifact root; only bounded evidence belongs in Git.
Implementation commit: `4b16b29`. [Machine-readable evidence](frame-preparation-evidence.json)
records exact source/log/binary hashes and final Linux source agreement. See
[reproduction commands](frame-preparation-reproduction.md). The baseline includes the
new benchmark harness over the original `2f1cd28` scene; its measured method is unchanged.

Cursor/reference commands now publish overlays without querying the envelope or
replacing waveform geometry. Camera commands change authoritative input immediately;
preparation coalesces them at the next frame boundary. Skia retains immutable data in
three fixed slots, rather than copying an array on each cursor frame. The GPU adapter
updates two disjoint ranges in its existing persistent buffer. Overlay publication is
16 or 32 bytes; idle publications upload neither range. There are at most two batched
draw calls. This is CPU frame ownership, not a production GPU frames-in-flight design.

The three admitted writable spans provide 393216 bytes of usable instance capacity,
excluding pool over-rent, managed headers and pool metadata. This is a capacity
calculation, not measured process memory. The scene's sample/hierarchy arrays are unchanged.
On saturation the previous complete frame remains drawable; no obsolete command queue
is accumulated. Accepted commands remain in current state until a slot becomes available.

## Measurements

Windows 11, Intel i5-10505, .NET SDK 10.0.404/runtime 10.0.15, BDN 0.15.8 ShortRun.
The same measured method invokes Cursor and reads RectangleCount (frame preparation).
Initialization and cleanup are outside the measured operation. These are CPU operation
means, not frame times, GPU timestamps, presentation latency or 120 Hz qualification.

| Samples | Before mean | Final after mean | Before/after managed allocation |
|---|---:|---:|---:|
| 1000000 | 476.0 us | 1.499 us | 911 / 911 bytes |
| 10000000 | 906.8 us | 1.441 us | 916 / 915 bytes |

ShortRun has only three measured iterations and wide confidence intervals: final
99.9% error is +/-1.6047 us and +/-0.7831 us respectively. The initial after run
(1.546/1.551 us) overlapped a test build and is retained separately. The final rerun
ran after the other ViewportForge qualification jobs finished; this shared workstation
was not exclusively reserved. No precise universal speedup factor is claimed.
Status formatting still allocates; draw
operation objects, Skia paint and UI text also allocate. Zero-allocation acceptance is open.

## Verification and traceability

| Requirement | Implementation | Evidence |
|---|---|---|
| VF-FRAME-001 | WaveformGeometryPool, WaveformScene, Skia Operation | BusySlotsKeepLastCompleteFrameAndRetryLatestCameraAfterRelease; RetiredSceneRetainsOnlyBuffersStillBorrowedByRenderer; ConsumerReleaseRacingProducerRetirementReturnsEveryRentOnce |
| VF-CURSOR-001 | Scene data/overlay revisions, RawGpuProbe ranges, WaveformGpuHost | CursorFramesNeverQueryOrReplaceWaveformGeometry; DisjointLayersMatchContiguousOracleAndRejectInvalidRangesAtomically; demo 100-command cursor burst |
| VF-COALESCE-001 | TryPrepareFrame, coalesced dispatcher callbacks | CameraBurstAppliesAllCommandsButPreparesOnlyLatestState; RandomBurstsMatchImmediateCameraWithoutRepeatedReduction; malformed-input tests; actual smoke |
| VF-INTERACT-SLICE-001 | retained Skia draw and local clipping | retained-frame pixel comparison; SkiaFramePreservesSurroundingControlsOutsideViewportClip; real Linux captures |

The five new contract tests were first observed failing on missing APIs before
implementation. A real Skia smoke then failed with Avalonia's render-pass invalidation
exception: status updates now post one coalesced callback after rendering. Visual
inspection also found the inherited unbounded canvas clear erasing surrounding controls.
The clipping regression failed on a translated unbounded canvas before an explicit
local clip made it pass. Existing clipped-canvas behavior alone did not expose that bug.

CsCheck runs 200 generated camera bursts (1–80 commands each), seed `1234567890123`.
The release/retirement race runs 100 scenarios. Analytical sample-level geometry checks
cover every known sample of a 1000-sample signal; pin projection allows 0.0001 normalized
error at a 1e12-second epoch because double timestamp spacing is approximately 0.000122 s.
These are finite campaigns, not a concurrency or numerical proof. Existing malformed
argument fuzz/property campaigns also execute in the main test suite.
Dafny was not found on PATH; no verifier proof or generated C# is claimed for the
considered retirement/lower-bound candidates.

Windows physical scope: 84 rendering/interaction tests passed, zero failed/skipped,
with explicit native and HWND opt-in. Independent model: 13 passed. Linux software
Vulkan scope: 83 passed, one Windows-only HWND test skipped, zero failed. Linux's
llvmpipe CPU adapter is not physical GPU qualification. CI definitions include these
tests automatically; no remote CI was dispatched and no CI pass is claimed.
The final normal Release build succeeded with zero warnings/errors. A separate CPU-only
run passed 76 tests and explicitly skipped eight native-GPU/Windows-desktop cases.

Windows Coverlet Release aggregate (SurfaceProbe + EngineeringModel in the rendering
test process): 636/1365 lines (46.59%), 399/1172 branches (34.04%). New scene scope:
98/101 lines, 77/90 branches. New pool including Slot: 30/31 lines, 21/24 branches.
UI dispatcher and child-process smoke paths are not coverage-instrumented. Native
allocation reclamation, forced device loss and GPU memory accounting remain unmeasured.
Coverage does not establish behavioral completeness.

The initial Stryker 5.2.0 CPU-only scene/pool campaign scored 55.38%: 139 killed,
102 survived, 5 timeout, 14 no coverage, 126 compile errors, 2016 ignored (mostly
out-of-scope files). It prompted stronger analytical geometry, marker, notification,
zoom and disposal assertions. Unsafe native/GPU handle code is intentionally excluded.
Survivors remain a verification limitation; no production mutation threshold is closed.

The strengthened CPU-only rerun scored 75.38%: 191 killed, 51 survived, 5 timeout,
13 no coverage, 128 compile errors and 2030 ignored. It ran two test sessions for
4m20s without runaway intervention. It targets only the unchanged scene/pool logic;
later Skia clipping and upload disposal checks are covered by their own regressions.
The first attempt to narrow test projects from solution context was rejected by
Stryker; the successful checked-in configuration runs from experiments/SurfaceProbe.
Remaining survivors include boundary comparisons, diagnostic strings, synthetic-signal
variants and pool error/retirement branches. They are not all classified as equivalent.
No claim of complete mutation coverage or production readiness follows from the score.

## Review and limits

One fresh-context simulated engineering reviewer inspected pool ownership, retirement,
saturation, scheduling and GPU ranges; no actionable findings were returned. This was
source review, not independent execution or external expert participation. Subsequent
visual QA exposed the clipping bug and its failing regression drove the fix.
Final self-review also found UpdateInstances had moved argument validation ahead of
the existing disposed check. The new disposed-empty-upload assertion failed before
restoring ObjectDisposedException precedence, then passed on Windows hardware.

Windows desktop is locked, so its programmatic smokes do not constitute visual QA.
Linux runs use X11/XWayland and startup scale 1.5. Captures must wait for the explicit
smoke capture-ready output; a fixed two-second delay captured incomplete startup UI.
Skia can retain one compositor borrower at Window.Close; the pool correctly defers its
return until operation disposal. A unit test verifies eventual final-borrower return;
the close-time diagnostic does not claim compositor retirement has already finished.

Windows and Linux Native AOT publishes succeeded with dedicated RID lock paths; both
Skia and native WebGPU smokes passed from the native executables. Canonical normal
locked restores passed afterward. Windows used Intel UHD 630 / D3D12 driver
31.0.101.2141; Linux used llvmpipe Mesa 25.2.8 / LLVM 20.1.2 / Vulkan. Windows AOT native
smoke submitted 107 frames, prepared three data generations and four overlay generations,
and uploaded 63120 changed-range bytes across the run (excluding initialization).
This count is not an FPS or latency measurement. Linux layout generated different
resize counts; do not compare total uploads as equal-workload throughput.

![Linux Native AOT Skia at 150 percent after the cursor burst](images/frame-preparation-skia-linux-150.png)

Real StrictDoc 0.33.0 exported all 26 draft requirements; Sphinx 9.2.0 built with warnings
treated as errors after correcting the new heading underline. No draft requirement is
promoted to production acceptance by these bounded experiments.

Open work: production backend contracts, GPU frames-in-flight and resource accounting,
device-loss recovery, text atlas, general hit testing/selection, full typed-command/MCP
exposure, streaming/nonuniform waveform storage, physical Linux/macOS, live DPI changes,
integrated/discrete qualification, GPU copy timestamps and proper 120 Hz pacing.
The composed D3D11 snapshot path remains provisional under ADR-0005.
