# M1 raw ownership continuation — 2026-12-03

Implementation: **a9ed12b**. This is an offscreen experimental raw FFI path, not a
production backend, general allocator, Avalonia adapter or completed M1 milestone.
Existing managed-wrapper/desktop probes remain baselines with their previous limits.
The package/header/runtime versions are unchanged: WebGPUSharp 0.5.8, binding commit
92efeb053e7d6e73bb65bfc81e4c75acfdab6766, .NET SDK 10.0.404/runtime 10.0.15.

## Change and evidence

RawGpuProbe owns native creation references directly and never borrows wrapper-owned
handles. Target/view persist; encoder/pass/command references are lexical. Normal
shutdown waits for queue completion before dropping target/pipeline ownership. Failed
or pending waits do not register another callback during disposal. NativeCompletion
uses one fixed unmanaged state record with separate owner/callback references; normal
queue waits reuse it. A never-delivered callback can retain its record rather than
freeing userdata still referenced by native code. Sequential owner and exactly-once
callback assumptions are explicit; arbitrary pointers/duplicate callbacks are unsupported.

Current Windows campaign `qualification-20261203T195616664` passed **18 process steps**
with source/build inputs unchanged before and after the run. Exact commands, exits and
logs remain under CODEX_ARTIFACT_ROOT/ViewportForge/win-x64/<campaign>. The bounded
raw-ownership-source-hashes.json identifies its inputs; line-ending normalization can
change byte hashes across checkouts. Initial raw artifacts are in windows-x64/
raw-ownership-20261203-112313; no generated binaries or full logs are committed.

Observed on Intel UHD 630 / D3D12 / IntegratedGPU, driver 31.0.101.2141:

- Pixel reference: **524288 pixels** each at counts **1, 129, 16384**, including first,
  partial and final instance rows. BGRA tolerance one quantization unit, exact alpha
  and pixel coverage at integral 1024×512 boundaries. Fractional-edge/AA equivalence
  and double/integer engineering coordinates remain unqualified.
- Repeated create/render/readback/dispose and double-dispose cases passed; rendering
  after disposal was rejected. Normal reference cases acquired/released 14 tracked
  references; 20 warmups plus 240 measured frames acquired/released 788.
- Real non-null abandoned adapter/device results were released with owner disposal
  both before and after callback delivery. Four result-release calls and balanced
  callback state were verified. MultipleDevicesPerAdapter is not enabled; fresh
  adapters are used for extra device requests.
- Pending WaitAnyOnly queue callback shutdown passed without overlapping registration.
  CPU tests also simulate timeout unwinding followed by late completion. A deliberately
  forced driver wait timeout or actual device loss has not been qualified.
- Malformed WGSL produced native validation diagnostics, was rejected specifically as
  RawGpuValidationException, and partial construction left zero tracked references and
  callback states. Unrelated adapter/device failures are not counted as shader rejection.
- Windows x64 Native AOT executable ran raw-check and eight-cycle raw-lifecycle.
- Linux x64 JIT and Native AOT ran raw-reference and lifecycle checks on llvmpipe
  CPU/Vulkan (Mesa 25.2.8, LLVM 20.1.2), not a physical Linux GPU. Exact pinned SDK,
  clang 18.1.3 and the previously isolated libc++/libc++abi/libunwind 18 runtimes were
  reused. Native library dependencies were not installed globally. Dynamic-buffer
  limit reduction warnings remain software-driver observations, not GPU qualification.

Reference counters describe **tracked application-owned references and explicit native
release calls**. They are not independent measurements of native/GPU allocation,
residency, leaks or driver reclamation. Recording-reference release after submission
relies on the native runtime retaining submitted work; queue completion is included
in normal measured frames and shutdown. VF-OWN-001 remains open for the full framework.

## Tests, coverage, randomized checks and mutation

Windows default: **26 passed, 3 explicitly skipped, 0 failed**. Native opt-in:
**29 passed, 0 skipped/failed**. Linux native opt-in with explicit software allowance:
**29 passed, 0 skipped/failed**. Native tests have Category=NativeGpu and require
VIEWPORTFORGE_NATIVE_GPU_TESTS=1; software additionally requires
VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=1. Otherwise integrated/discrete hardware is required.
CPU CI therefore does not silently qualify GPU behavior. Workflow definitions were
updated, but no CI was dispatched or pushed.

New CPU checks include completion/reuse, overlapping/premature consumption rejection,
explicit handle-result transfer, idempotent disposal, null userdata rejection,
2000 finite concurrent disposal/completion schedules and 10000 CsCheck integer-status
samples with seed **1234567890123**. No counterexample was found. Existing workload
properties use the same replay seed. This is randomized state/input testing, not an
arbitrary-pointer, shader or native-driver fuzz campaign, and not a formal proof.

Coverlet SurfaceProbe assembly scopes (including generated interop):

| Execution scope | Covered lines | Covered branches |
|---|---:|---:|
| CPU suite only | 44/458 (9.61%) | 20/360 (5.56%) |
| CPU + physical native tests | 217/458 (47.38%) | 113/360 (31.39%) |

Within the physical scope, NativeCompletion has 100% line / 92.30% branch coverage;
RawGpuProbe has 97.10% line / 70.16% branch coverage. CLI and managed-wrapper/Avalonia
paths are not covered by these unit/native tests; their command-line smoke checks
are separate. Benchmark/qualification-runner coverage and AOT coverage are unmeasured.
Do not compare these denominators with the smaller initial prototype as equivalent scope.

Stryker.NET 5.2.0, two workers, **CPU-only**, Workload.cs + NativeCompletion.cs:
806 generated candidates; 51 compile errors, 11 no-coverage, 12 block-filter exclusions,
682 mutate-filter exclusions; 50 tested: **42 killed, 4 survived, 4 timed out, 0 errors**.
Reported score **75.41%**, including uncovered applicable mutants in its denominator.
Timeouts are mutant outcomes, not baseline test failures. No runaway intervention.
Survivors: three diagnostic-string removals and a NativeMemory.Free omission. The latter
exposes a real verification limitation: logical counters cannot prove actual native
freeing. Independent allocator/leak instrumentation remains necessary. Native result
release branches run in opt-in native coverage, not in this CPU mutation campaign;
unsafe handle mutations were not run against the physical GPU.

## Exploratory performance

Same procedural 16384 rectangles, no dataset transfer/culling/LOD/text. Wall time
includes encoding, submission and queue completion, not GPU timestamps or display.
Shared workstation, 20 warmups then 240 samples; sorted index ceil(p*(N-1)).

| Raw path | p50 ms | p95 ms | p99 ms | Worst ms | Calling-thread B/frame |
|---|---:|---:|---:|---:|---:|
| 1280×720 | 0.7696 | 0.8257 | 0.8633 | 2.1438 | 2.00 |
| 3840×2160 | 2.2383 | 2.3051 | 2.4119 | 3.9278 | 2.00 |

BenchmarkDotNet 0.15.8 ShortRun, one launch/three warmups/three iterations:
720p mean **661.326 us**, SD 8.746 us, 99.9% error half-width 159.554 us;
4K mean **2.111 ms**, SD 0.002 ms, error 0.039 ms. MemoryDiagnoser reported `-`
(no managed allocation reported in that method's measured scope). The standalone
harness above observed nonzero calling-thread deltas. These different measurement
scopes do **not** establish a general zero-allocation guarantee or allocation attribution.
No whole-process/native/GPU memory measurement or presentation/latency qualification.

The first BenchmarkDotNet run returned no measurements because the generated Windows
DLL path was too long. Redirecting both the host build via --artifacts-path and reports
via --artifacts to the shorter E: run fixed native loading. A zero tool exit with NA
benchmark results was not treated as a successful measurement. Broad speedup claims,
120 Hz application qualification and data-scale claims remain unsupported.

## Reproduction and review

Use README commands, locked restore and existing qualification runner. Native unit
coverage: set VIEWPORTFORGE_NATIVE_GPU_TESTS=1 and VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=0 on a physical
Windows workstation.
Linux software checks set it to 1 explicitly. Always inspect the reported adapter.
Raw CLI modes: raw-check, raw-reference, raw-gpu, raw-lifecycle (default eight cycles,
maximum 64). AOT uses the existing per-RID lockfiles; ordinary locked restore still works.

A simulated source reviewer found timeout masking, missing non-null abandoned-result
coverage, broad shader-error classification and counter-scope concerns. Fixes and native
integration checks were incorporated; the reviewer confirmed no remaining important
source defect within the declared contract. Source review is not independent GPU
execution or external expert participation. A subsequent source check moved device
callback reservation after fresh-adapter preparation to avoid reserving an unsent callback.
Native ABI mismatch/pre-call submission failures and never-delivered callbacks are not
exhaustively injected; the matched package/runtime assumption remains required.

Next: independent native-memory leak tooling, broader timeout/loss injection, raw
presentation ownership, then compositor image/semaphore interop and persistent uploaded
irregular data. No M2 contracts or new reusable GUI controls were introduced.