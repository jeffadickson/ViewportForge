# Decision experiment: shared composition and interactive waveform

## Provisional engineering verdict

The evidence supports continuing the WebGPU/Avalonia architecture, with an explicit
platform adapter and an accepted GPU snapshot-copy path. It does not support claiming
zero-copy,120Hz/under20ms input latency, completed M2/M3, or production qualification.
Windows matched-adapter DawnD3D11 -> Avalonia composition now executes; this supersedes
the unexecuted producer-bridge status in the historical M1 report. Native-child/Skia
fallbacks remain necessary for platforms where compositor interop is unavailable.

The small engineering slice demonstrates more than filled rectangles: uniform analog
data with spikes and unknowns, exact visible envelopes, a nearby-origin double camera,
typed pan/zoom/cursor lookup and a pinned reference with delta-time readout. The model
is UI/backend-independent. It is experimental code under experiments/, not the production
Core contract. Selection,2D CAD, text atlas, streaming, memory mapping, nonuniform/digital
storage, integer simulation time, MCP/undo and full M2/M3 acceptance remain open.

## What actually changed

The exact WebGPUSharp0.5.8 Windows DLL matched SHA256 byte-for-byte with the
`dawn-m155-42d0e90` build release. That release includes its matching webgpu.h and names
Dawn commit42d0e90fe3552a2a8e95ca8e506bc19bbda12729. This retired a key M1 unknown and
allowed a narrow Dawn extension bridge instead of guessing current layouts against an
unidentified binary. Source identity and C/managed layout sizes are recorded in
research/dawn-shared-bridge.json and DawnAbiTests. A C compiler independently confirmed
pointer64 sizes48/32/24/24/48/48 and keyed-mutex offset24 from the matching header;
the native LUID request shape is verified additionally by a rejected bogus-LUID request.

CompositionProbe uses maintained Vortice.Direct3D11 bindings for DXGI/device/texture
ownership. A texture has BGRA8Unorm, opaque alpha, top-left origin, NT shared handle and
keyed mutex. The compositor LUID selects the native D3D11 allocation adapter and Dawn
D3D11 adapter. WebGPU requests the shared-memory feature and disables D3D11 fences for
this keyed-mutex trial. Producer access begins/ends at key0; queue completion precedes
consumer UpdateWithKeyedMutexAsync(key0,key0). One image is in flight. Consumer retirement
is awaited before producer/texture/NT-handle release, including resize generations.
The independent D3D11 producer uses a global handle and producer0->1/consumer1->0.

Real negative checks reject key99 on a fresh mutex with WAIT_TIMEOUT258 and reject a
bogus adapter LUID through native DXGI. A valid renderer then succeeds. Repeated stop and
dispose operations are exercised. Application-reference balance is checked by the shared
producer wrapper; this is not an independent driver-memory leak measurement. On uncertain
consumer retirement, resources may be retained instead of destroying a live borrower;
forced loss, cancellation/timeout recovery and hostile resize/destruction remain unqualified.

Normal rendering performs no CPU framebuffer readback. The pinned Avalonia imported-image
consumer allocates/copies a GPU snapshot texture. This is source-visible copy behavior,
not an independently instrumented GPU-copy count or isolated copy-duration measurement.
Producer/consumer wall-time stages include different work and must not be subtracted to
claim a copy cost. No GPU timestamp or presentation measurement was made.

## Representative data and interaction

UniformWaveform owns a copied raw double array plus a binary hierarchy of64-sample block
summaries. Each query writes exact half-open bins into caller-owned storage. Partial
boundaries are scanned exactly; known extrema and NaN unknown counts remain distinct.
A mixed bin shows known extrema as a vertical envelope, not a joined time-domain line;
unknown count is shown in the readout. This is not reconstruction of within-bin gaps.
All-unknown bins produce NaN extrema and are not silently drawn at zero.

The sample defaults to1M and deliberately limits the interactive decision trial to10M
samples. The broad100M objective is not qualified. Model array payload is8,750,168B for1M
and87,500,216B for10M, excluding CLR headers. The UI also retains its source sample array
and bounded geometry/text/frame snapshots, so this model metric is not whole-app memory.
Preparation is O(N); visible output is capped at8192 envelope bins plus two cursors.
GPU storage is persistent; bounded geometry uploads occur only when scene revision changes.

The axis uses epoch1e12 seconds and .001-second nominal sample spacing. World values stay
double until nearby-origin screen projection, then become normalized relative f32 GPU
rectangles. Double representability remains a limit; this does not implement arbitrary
extreme-coordinate precision or exact integer timestamps. Seeded camera tests use stated
ULP-based tolerances in their finite nearby-domain campaign; they are not formal proof.

Both adapters invoke shared typed model operations for pan, cursor-centered zoom and
cursor lookup. A reference marker stays at its pinned world time as the camera changes;
the readout reports delta_t. Native HWND pointer capture handles drags outside the child;
zero vertical wheel delta does not zoom. Skia publishes an immutable geometry snapshot
because its compositor thread must not read the mutable UI scene. That snapshot allocates
on changed frames; no whole-UI zero-allocation claim is made.

## Executed numerical and performance evidence

Windows SDK10.0.404/runtime10.0.15, Intel i5-10505 and UHD630 driver31.0.101.2141.
WebGPU native-child path uses D3D12; shared composition uses DawnD3D11. These are different
backend/workload/presentation paths, so these runs cannot rank composition versus child
hosting speed. Linux WSL Ubuntu24.04 selects Mesa25.2.8 llvmpipe CPU/Vulkan; it is software
correctness/portability evidence, never physical Linux GPU qualification.

Model tests:13passed,0failed,0skipped. The Debug campaign reported Coverlet118/118lines and48/48branches (100%); final Release reported90/90lines and46/46branches (100%).
Formatting and build/sequence-point configuration change denominators; do not compare those counts as a coverage improvement. Tests cover every interval of257 samples, a deep odd16385-sample hierarchy,
independent scans, extrema/unknowns/snapshot ownership, empty/malformed intervals, exact
storage payload and query allocations. CsCheck seeds5646120312345 and5646120398765,
plus finite independent Random seed0x5646 and deep-range seed0x123456, are retained.
Dafny was considered but no installed verifier was found; no solver proof is claimed.

Model-only Stryker5.2.0:164created,16ignored,148tested;122killed,18survived,8timeout,
0errors; score87.84%. Survivor dispositions are source inspection, not formal equivalence:
redundant validation, cost-changing range decomposition, nonnegative shifts and an unused
partial summary. Performance sensitivity of those mutants is unmeasured. Timeouts are
not assertion kills. A file-lock warning during mutated-assembly restore was corrected
by rebuilding normal assemblies and rerunning tests. Raw unsafe GPU handles were not mutated.

BenchmarkDotNet0.15.8 ShortRun (3measurements/3warmups/1launch) compared equivalent4096
half-open output bins; Setup independently verified full-scan and hierarchy outputs.
No task-owned GPU/mutation campaign ran concurrently with the benchmark. Error below is
the99.9% confidence-interval halfwidth, not a per-query percentile.

| Samples | Hierarchy mean ms / error | Full scan mean ms / error | Managed allocated/query |
|---|---:|---:|---|
|1M|1.319 /0.5558|1.725 /1.3231|MemoryDiagnoser `-` both|
|10M|2.627 /0.3463|16.387 /2.7555|MemoryDiagnoser `-` both|

Independent direct query probe:30warmups then240 individual measured queries,4096 bins,
caller-owned arrays. Timing includes the exact query only, no GPU/UI work. Direct quantiles use upper rank ceil(p*(n-1)) in a zero-based sorted array.

| Samples | p50 ms | p95 ms | p99 ms | worst ms | calling-thread B/query | setup+oracle ms |
|---|---:|---:|---:|---:|---:|---:|
|1M|1.4565|2.1422|2.3908|2.5341|0.00|47.623|
|10M|3.1465|4.2120|4.6831|4.7065|0.00|209.420|

These results support bounded visible reduction at the tested sizes. They do not prove
arbitrary dataset independence, end-to-end frame budgets, SIMD execution or a GPU-compute
advantage. Scalar summaries and a direct CPU scan are compared; GPU reduction is not implemented.

One Windows AOT composition run completed118updates/3resize generations. Producer
queue-completion+EndAccess timing n118: p50 1.093ms,p95 7.654,p99 7.772,worst7.969.
Consumer awaited snapshot-update including UI scheduling: p50 8.937ms,p95 14.822,
p99 17.545,worst17.597. Startup included; nearest-rank percentiles; first256 bounded
samples. This smoke is not a controlled benchmark or presentation/input-latency result.
The display/compositor pace is part of the wait. No120Hz or under20ms target is closed.

Reproduction is in decision-reproduction.md. The final execution scope is recorded below.

The Windows computer-use screenshot attempt returned the lock screen even when the
owned composition window was selected. Its actual overlay/clipping pixels were therefore
not visually inspected. The executable creates the overlay/clipping scene and awaits
real imported updates, but pixel-level Windows composition conformance remains open.

## Final qualification and coverage

Final Windows qualification ID `qualification-20261204T054829628`:29/29 process steps
passed,0timeouts, source hashes unchanged before/after.73rendering/interaction tests
and13model tests passed (86total,0fail/skip in this scope). Normal build was warning-free.
CPU-only rendering scope passed66/failed0/skipped7 (six native-GPU cases and one HWND
case), plus13independent model tests. Linux native-software scope passed72/failed0/
skipped1 (Windows HWND only), plus13model tests; this is not physical Linux qualification.
The direct/native GPU flags are explicit and CPU CI never substitutes for hardware.

| Final measured coverage scope | Lines | Branches |
|---|---|---|
| Windows rendering/interaction tests, SurfaceProbe+EngineeringModel aggregate |546/1243 =43.93%|309/1054 =29.32%|
| Same assemblies in CPU-only rendering tests |257/1243 =20.68%|137/1054 =13.00%|
| Independent model Release tests, EngineeringModel only |90/90 =100%|46/46 =100%|

The two aggregate reports include different executed paths, not different claimed GPU
qualification. CompositionProbe's separate hardware child process is not coverage-
instrumented; its line/branch coverage is unmeasured. Broad UI/fault/device-loss paths
remain unmeasured. Do not add separate report percentages together or treat100% model
coverage as whole-application coverage. Model mutation is the executed new algorithm
scope; unsafe GPU handle paths were intentionally not mutated.

The final source snapshot is decision-source-hashes.json (exact checkout bytes; Git
normalizes LF). Provenance snapshot JSON files are explicitly excluded from recursive
source-input hashing, while code, build/package/RID locks, requirements, workflows and
.editorconfig are captured. Native header/runtime identity is separately recorded in
research/dawn-shared-bridge.json. Source normalization/build configurations and earlier
predecessor reports are not silently relabeled as new runs.

Current published native executables ran both waveform adapters on Windows and Linux,
and real WebGPU composition on Windows. Windows SurfaceProbe and Linux SurfaceProbe
AOT builds were warning-free. CompositionProbe still emits SharpGen.Runtime IL2104;
its tested operations execute successfully, but full binding trim safety is unresolved.
Separate committed RID locks were used and normal locked restore was rechecked. The
Windows/Linux waveform smoke checks include pinning a reference, nonzero delta-time,
zoom anchoring, pan, resize, actual rendering and balanced normal shutdown.

![Native AOT Linux waveform after interaction at 150 percent startup scale](images/decision-waveform-linux-150.png)

This actual Linux X11/software-Vulkan window capture was visually inspected. It shows
scaled controls, a visible reference button, data/spikes and both markers after pan/zoom.
It is not a golden-image test or Windows composition pixel proof. SHA256:
`1AE012877FB0BDB86A9B13DD0841D14BC2A553DB563452F22251BE53AEEDCF9E`.
An earlier first-second capture occurred before drawing and was black; it was not accepted
as UI evidence. The retained image was captured after the running view rendered.

Simulated independent review identified the mutable Skia publication race; immutable
per-operation snapshots and a real SKCanvas pixel regression corrected it. Follow-up
source review found no remaining important defect in the bounded corrections. A final
represented-time lower-bound search avoids inverse-division rounding pulling an out-of-
view spike into an edge bin;3000adjacent-double boundary assertions cover the fixed
clock domain, with explicit NaN/infinity rejection. These are finite tests/source reviews,
not external expert participation, formal proof or complete production validation.

StrictDoc0.33.0 exported23stable Draft requirement IDs. Sphinx9.2.0 warning-as-error
build and C# XML documentation generation passed. CI definitions now include the model
suite, but no workflow was pushed or dispatched; no remote is configured. Reproduction,
license/provenance and milestone gaps remain in the linked repository records.

## Fixed 4K texture follow-up

After the combined29-step run, an opt-in `--4k` composition case was added and executed
in both Release/JIT and Native AOT. It forces the producer/shared snapshot image to
3840x2160 while scaling into the actual control, independently of display dimensions.
This exercises33,177,600bytes of BGRA texture payload, not a4K display or isolated GPU
bandwidth measurement. The visual resizes still occur, but the fixed image remains one
generation; earlier default-size runs exercise three imported-image generations.

| Fixed4K path | updates | Producer completion p50/p95/p99/worst ms | Consumer awaited update p50/p95/p99/worst ms |
|---|---:|---|---|
|Release/JIT|106|3.966 /9.786 /11.122 /121.055|4.452 /13.481 /20.645 /256.156|
|Native AOT|110|4.074 /11.210 /11.556 /16.815|5.324 /14.537 /23.453 /47.631|

Startup is included; stages retain their previously stated boundaries. The native trial
rejects wrong-key/bogus-LUID requests and shuts down normally. Producer p95 alone exceeds
the8.33ms objective in this trial. The consumer number includes compositor scheduling and
cannot be isolated as pure copy cost or added as a universal frame-time prediction.
The loop also deliberately delays16ms after each completed update; it is not a120Hz
pacing implementation. These observations leave high-refresh4K performance unqualified,
not a proof that WebGPU can never meet it.

Therefore continue the backend-independent model/WebGPU evaluation, but keep this composed
D3D11 snapshot path provisional for a120Hz production requirement. Profile actual GPU
timestamps, copy/allocation churn and properly overlapped frame ownership before selecting
that production host. Complete focused M2 resource/precision work before expanding M3
feature breadth. Cursor changes currently rebuild the prototype envelope as part of one
scene revision; separating cursor overlays and coalescing camera work is another future
normal-entry-point optimization, not a claimed improvement in these measurements.

EOF-only whitespace normalization followed the combined qualification; the whole Release
test suite was rebuilt and passed73rendering/interaction +13model tests afterward. The
source evidence retains both combined-run and final-test input hashes and the five
normalization paths. The later opt-in4K change is separately identified with its real
JIT/AOT execution evidence. Historical AOT/source hashes are not silently relabeled.

Implementation commits: c180787 (independent model),52547f5 (shared WebGPU bridge),
e22c136 (interactive slice and qualification entry points). The final documentation commit
adds evidence/provenance; it does not claim new test execution from historical reports.
