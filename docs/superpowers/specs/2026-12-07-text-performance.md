# Local text performance qualification

User outcome: compare GPU-native text with Skia on this workstation and finish a
bounded, reproducible text qualification. Reuse the existing pinned Noto Sans cache,
immutable frames, WebGPU glyph backend and Avalonia Skia lease. No font/backend rewrite.

Approach: one native qualification app prepares identical engineering labels on the
UI owner, then uses the compositor's leased GRContext for GPU Skia, a raster SKSurface
for CPU Skia, and WebGpuBackend for WebGPU. GPU Skia is reported unavailable if the
actual lease is raster; it is never silently replaced by CPU and called GPU. All
backends use the exact same retained glyph masks/placements, white source-over and
opaque background. Separate complete rendering from shared shaping/preparation.

Compare static warm frames, moving retained frames, and cached changing labels.
Physical targets:1280x720 and3840x2160 at16px,3840x2160 at32px;256/4096 shaped
placements, plus an8K4096/32px investigation. Report actual visible quads, shaping
and first-upload costs, initialization, p50/p95/p99/worst, strict current-thread
allocation with positive control, draw/upload/resource payloads, and process memory.
Run three paired rounds with alternating backend order and retain raw samples.
GPU timing includes CPU encoding/submission plus completion wait, not GPU timestamps
or monitor presentation. Skia uses Flush+Submit(syncCpu:true); WebGPU uses WaitIdle.
Readback is only for untimed differential correctness/export.

Qualification refinement after exploratory execution: also compare Skia's native
cached positioned text blobs on CPU/GPU, using the pinned font and the same shaped
integer baselines. This secondary reference uses Skia's own font cache/rasterization,
so report pixel deviations separately; it is not the identical-mask oracle. The
existing per-glyph-image adapter and native text batching must not be conflated.
The first exploratory full run was interrupted before dense-case completion and is
not accepted timing evidence. Use bounded sampling: up to240 frames, at least12,
stop after at least1second of measured drawing; warmup up to60, at least10, stop after
250ms. Quick functional mode remains3warmups/8samples. Record actual counts per
series; with12samples nearest-rank p99 equals worst and has limited tail resolution.
This retains every workload and three paired rounds while bounding expensive paths.

Validate a small real-font fixture and representative full-workload images against
Skia CPU (document channel tolerance, mismatched pixels, coordinates, image hashes).
No silent fallback/missing glyph. Verify repeated resize/recreation, atlas growth,
negative input, disposal and bounded caches using existing tests plus focused harness
tests. NativeGPU tests remain opt-in. NativeAOT and a real visible preview are required
where supported. CPU/native allocation totals and platform/hardware breadth are
separate limits.120Hz is a measured pass/fail per workload, never inferred globally.

Alternatives considered: reuse synthetic GPU probe alone (not comparable or actual
text); CPU Skia alone (useful baseline but omits Avalonia's GPU path); native-host FPS
comparison (confounds presentation/pacing and cannot measure monitor latency). The
three-path offscreen comparison plus real native preview gives the required evidence.

Ruling: existing user instruction authorizes the qualification; no new dependency or
rendering architecture is selected. Dafny is not useful for this native timing path;
percentile/validation logic will use analytical tests, not a proof claim.
