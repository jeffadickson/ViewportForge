# ADR-0002: WebGPU candidate with Skia baseline; defer final binding choice
Status: Provisional, 2026-12-03.
Context: A maintained managed binding and matching native ABI must work on three OSes,
under AOT, with deterministic ownership and Avalonia integration.
Decision: Execute WebGPUSharp 0.5.8/Dawn as an M1 trial; retain pinned SkiaSharp baseline.
The managed WebGPUSharp API is rejected for production ownership. Investigate raw
handles or another maintained binding before committing to a production backend.
Native distribution: package RID-specific matched native libraries; pin package locks
and SHA-256 runtime evidence. Never substitute wgpu-native for Dawn under an assumed
shared ABI. Build native runtime from pinned source if required extensions are missing.
Collect native third-party notices/SBOM, OS minimums and native dependencies before release.
Alternatives: Silk.NET/wgpu-native, SDL3 GPU, bgfx, direct Skia, Veldrid.
Evidence: decision-matrix.md; actual managed base-class source and runtime trials.
Consequences: Bundled platform files are not platform qualification. No production
package is distributed by this commit. Raw FFI explicit release remains unverified.
M1 continuation: the existing package's raw FFI has now been exercised offscreen,
with lexical recording handles, persistent target/view, explicit application-reference
release, stable callback userdata and native negative tests. See raw-ownership-results.
This updates the executable evidence, not the provisional production selection:
raw presentation, imported-image synchronization, device loss and independent native
memory-reclamation instrumentation remain open.

Presentation continuation: explicit raw reference ownership now extends to Windows
HWND and Linux x64 X11 child/standalone surfaces, including uploaded instances and AOT.
See m1-results.md. Imported-image producer synchronization, forced device loss and
independent native-memory reclamation remain unqualified; the backend choice stays
provisional. The historical managed CLI is retained for measurement only.
