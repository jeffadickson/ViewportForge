# Weighted decision matrix (provisional)

Scores are engineering judgments from 1 (weak/unverified) to 5 (strong fit), not
benchmark measurements. Weights sum to 100. Unknown interoperability scores 2 rather
than treating an API claim as qualification. Raw-layer scores are conditional on
successful prototypes. Packaging/API stability means matched headers and native assets.

| Candidate | Platform 25 | Ownership 20 | Packaging/API 20 | Avalonia interop 20 | AOT 10 | Ecosystem 5 | Weighted /5 |
|---|---:|---:|---:|---:|---:|---:|---:|
| WebGPUSharp/Dawn raw layer, offscreen + child + Windows shared import executed | 4 | 4 | 4 | 3 | 4 | 2 | 3.70 |
| WebGPUSharp managed layer, executed | 4 | 1 | 4 | 2 | 4 | 2 | 2.90 |
| Silk.NET + matched wgpu-native, not executed | 3 | 4 | 2 | 2 | 4 | 4 | 2.95 |
| Matched native wgpu binding, not executed | 4 | 4 | 2 | 2 | 4 | 4 | 3.20 |
| SkiaSharp baseline, executed | 4 | 5 | 5 | 5 | 4 | 5 | 4.65 |

Formula: sum(score * weight)/100. Rankings must not override hard gates:
1. Explicit completion-gated ownership. Managed WebGPUSharp fails this gate.
2. Required custom render/compute/shader access and persistent engineering batches.
   Skia is the strongest host integration baseline, but does not alone establish the
   requested WebGPU-level control or GPU compute architecture.
3. No normal framebuffer readback; composition must match adapter and synchronization.
4. Windows and Linux execution, plus native AOT binary execution.

Recommendation: keep Skia as a real baseline/fallback; retain WebGPU as the primary
candidate, not a finalized selection. Compare the executed raw Dawn trials with matched wgpu-native
next. If neither can import/export safely to the compositor, evaluate native child
constraints against product needs, then SDL3 GPU/bgfx/native integration alternatives.
A one-point change in the 20% interop criterion changes totals by 0.20; current gaps
are large enough that decimal ranking is not a qualification decision.
Raw-layer follow-up: Windows physical and Linux software reference/lifetime evidence
is recorded in verification/raw-ownership-results.md. Score weights are unchanged;
explicit ownership does not qualify Avalonia sharing or driver reclamation.
M1 presentation evidence is in verification/m1-results.md. Actual Windows compositor
capabilities and pinned consumer source expose keyed-mutex-only sharing and a GPU
snapshot copy; the binding lacks the Dawn producer bridge. The interop score remains
2 because child hosting does not resolve those integration gaps. Scores are judgments,
not performance measurements or production qualification.

Decision-experiment update: Windows shared import now executes through a narrowly pinned
DawnD3D11 bridge on the compositor LUID, including native wrong-LUID rejection, keyed-mutex
negative checks, resize retirement and AOT. This supersedes the preceding unimplemented-
bridge status. Interop judgment rises from2 to3 (weighted3.70); Linux composition, zero-copy,
recovery and broader platform qualification remain unverified. The binding's public API
still omits the extension; original glue is isolated in the experiment. No score is a
performance result or production acceptance. See verification/decision-results.md.
