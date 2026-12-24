# M4 analog waveform qualification — 2026-12-05

**Verdict: bounded M4 complete.** M4 delivers reusable analog storage and an
interactive viewer, with an independent GPU compute experiment. Final Windows:
**389 passed,0failed/0skipped**. Final Linux: **386passed,0failed,3Windows-only skips**.
The17-step Windows integrated qualification passed with all304captured inputs unchanged.
The latest test-only boundary additions were subsequently exercised in both full suites.
Final acceptance/counts/source provenance are recorded in `m4-evidence.json`.
Windows physical execution, CPU-only checks and software/Linux execution are separate
scopes. No push, CI dispatch,120Hz or input-to-display qualification is implied.

## Implemented boundary

- `ViewportForge.Data`: copied uniform/nonuniform samples, exact-length read-only f64
  mapping, exact min/max/unknown hierarchy and SIMD construction. Up to1b samples is a
  validation bound;100M mapped samples is the executed large-data qualification.
- Acknowledged `AnalogStream`: bounded admission reservations, immutable reduced blocks,
  caller-retained snapshots, cancellation before commit and observed shutdown. Append
  allocates new data/metadata; old raw blocks are not reread. Metadata rebuild is O(blocks),
  with explicit retained-block budget. Historical readers add externally retained memory.
- `ViewportForge.Waveforms`: owner-thread typed interactions, independent time/voltage
  camera, pixel-time envelopes, gap-aware detailed lines, explicit unknown markers,
  measurement selection and nearest-sample inspection. Shared immutable frame-source
  boundary feeds existing Skia/WebGPU hosts and preserves rectangle API overloads.
- `WaveformViewer`: background preparation/stream acquisition, bounded UI ownership
  transfer, native text/axes/cursors, mapped and synthetic workloads, thirteen optional
  shared MCP tools. Values-only mapped files carry no timing metadata; CLI interval/origin
  explicitly determine interpretation.
- `ReductionProbe`: separate bounded f32 raw WebGPU compute/readback experiment, exact
  integer-key extrema, finite lifetime/fault tests and CPU comparison. Production f64
  sources are never silently converted to f32.

## Large-data evidence

The actual fixture contains100,000,000 double values (800,000,000B), isolated extrema
at-1e6/+1e6 and102unknown samples. Scalar/SIMD-built indexes match an independent file
scan, all4096bins and boundary/spike queries. Each summary hierarchy owns75,000,168B
payload, excluding managed headers and mapping/runtime metadata. Whole-process working
set while retaining both indexes was approximately0.96–0.99GB, not native allocation
accounting. The actual native GPU viewer opened this file with explicit1e-6s spacing
and1e12s origin, executed pan/zoom/cursor/history/reset/resize and closed normally.

Initial managed single-run generation/oracle/map-validation/scalar-build/SIMD-build
times were4576.8042/615.7090/460.5407/545.3015/348.0276ms. These are observations under
shared workstation contention, not statistically established construction speedups.
The final managed/AOT query reports and BDN summaries remain separate workloads.
Portable x64 AOT used2double lanes; JIT used4. Both100M independent-oracle runs passed,
with zero measured current-thread query allocation and152B escaping allocation control.

## Actual waveform command/render path

`AnalogViewportProbe` uses that100M mapped source through the real controller and
WebGPU backend.30warm/240measured iterations alternate a one-physical-pixel pan.
CPU includes command, per-time-pixel reduction/geometry and full batch copy. GPU adds
validation, upload, encoding, submission and queue completion. It excludes labels,
UI layout, GPU timestamps, actual monitor presentation and input latency.

| Target/view | CPU preparation p50/p99 ms | Preparation+GPU completion p50/p99 ms |
|---|---:|---:|
|1280x720 overview|2.3501/6.0347|3.2981/21.0061|
|1280x720 detail|0.0286/0.0426|0.671/12.6368|
|3840x2160 overview|6.6854/9.3102|13.0311/22.1233|
|3840x2160 detail|0.0334/0.054|1.6282/13.2963|

Observations from the frozen17-step run; exact p50/p95/p99/worst,
allocation, upload, draw and requested-GPU-payload counters are in the evidence.
No managed allocation was measured in either hot scope. This does not qualify whole-app
zero allocation: text/status/stream appends and native driver allocations are outside
these counters. Ambient build/mutation/AOT contention was uncontrolled, so worst tails
are retained and these runs are not controlled performance comparisons. Current4K
overview does not meet the8.33ms end-to-end120Hz objective on this Intel GPU.
This serialized completion measurement does not establish pipelined presentation throughput.

## CPU SIMD versus compute decision

The equivalent f32 experiment used100k/1M/10M samples and4096bins,30warm/240measured:

|Samples|CPU SIMD p50 ms|Full upload/compute/readback p50 ms|Resident compute/readback p50 ms|
|---|---:|---:|---:|
|100k|0.3539|0.7048|0.5263|
|1M|2.2023|3.2022|0.6370|
|10M|15.1447|41.2948|5.6239|

**CPU remains the default.** GPU transfer-inclusive work was slower at each size.
Resident-only measurements exclude input upload and represent a different workload.
These f32 direct scans cannot be compared as speedups against f64 indexed queries.
The Intel driver initially flushed arithmetic subnormals; integer-key WGSL min/max
preserves finite f32 extrema and canonical zero.86fixtures, partition properties,
fault/lifetime checks and actual physicalGPU tests cover this bounded experiment.
GPU timestamp timing, scientific f64 compute and broad device behavior remain open.

BDN0.15.8 ShortRun completed six CPU benchmarks. For1M/10M samples, scalar full scan
means were3614.6/34241.6us; SIMD1919.8/19596.7us; indexed4096bin queries565.9/1572.5us.
Only scalar/SIMD full scans are equivalent work. One launch/three measured iterations
has wide confidence intervals; cross-class ratios from joined output are meaningless.

## Verification/review disposition

Exact final pass/fail/skip totals, coverage, mutation outcomes, replay seeds and input
hashes are in the evidence manifest. Finite randomized tests and numerical oracles
are not proofs. The nearest-sample comparison uses an error-free midpoint residual;
independent BigInteger dyadic-distance tests cover subnormal and huge opposite/same-sign
cases. World-space clipping precedes projection; collapsed representable bounds,
offscreen envelope ranges and snapping overflow have regression counterexamples.

Simulated runtime/EDA, numerical/GPU and independent desktop/architecture reviews are
documented in companion review files. No external experts participated. Corrective
actions include retained-block limits, mapped native-pointer liveness, loaded-publication
readiness fencing and per-attachment progress coalescing without repaint feedback.
The native rendered-revision test checks preparation versus draw identity; it does
not exhaustively schedule every compositor detach/reattach race.

Both normal locked builds completed without warnings/errors. Windows hardware uses
Intel UHD630/D3D12 driver31.0.101.2141. Ubuntu24.04.5/WSL2 uses Mesa25.2.8 llvmpipe
software Vulkan; the three skips are the native Windows wheel fault and two HWND
presentation tests. New M4 Linux results do not rely on historical M3 runs. Windows
and Linux Native AOT DataProbe100M and final corrected viewer publication/smokes/MCP
passed with zero publish warnings; canonical normal locks remain intact. Linux viewer
uses Skia; native-child WebGPU remains Windows-only. No remote CI run was dispatched.

Coverlet6.0.4 and ReportGenerator5.6.3 measured the final full-suite union per production
module: Data250/258lines (96.90%),242/244branches (99.18%); Waveforms166/167lines
(99.40%),296/316branches (93.67%). Automation104/106lines,144/154branches;
Avalonia245/340lines,252/578branches. Host event/lifecycle coverage is incomplete;
external GUI/AOT smokes are not silently counted as instrumented coverage. Exact module
counts, scope, report hashes and tooling limitations are in the evidence. Linux report
source links generated on Windows can warn about inaccessible `/tmp` paths; XML metrics
remain measured. The first ReportGenerator install used an incompatible roll-forward
override; ordinary pinned tool restore/run succeeded without modifying the tool.

Stryker.NET5.2.0 campaigns retain their separate source/test scopes:

|Scope|Tool killed|Survived|Timeout|Tool score|
|---|---:|---:|---:|---:|
|Initial Data, before retained-block/liveness fixes|292|66|20|81.68%|
|Final source/stream/metadata hardening|200|40|22|81.32%|
|Source read/copy/offset/lower-bound contracts|51|5|17|93.15%|
|Three copy-contract survivor rechecks with stronger tests|3|0|0|100%|
|Initial waveform broad scope, earlier nearest/Fit snapshot|432|169|1|68.51%|
|Final nearest/Fit scope|59|8|2|88.41%|
|Initial MCP whole host|40|34|51|72.22%|
|MCP validation scope|61|8|16|90.59%|
|Object-recursion depth survivor recheck|1|0|0|100%|
|Compute CPU reducer|57|5|0|91.94%|

Tool scores count timeouts as detected and include uncovered candidates in their
denominator; timeouts are separate from the Killed column. A tool kill is not a claim
that every failure was an explicit assertion rather than an unexpected exception.
Scores are not summed
across overlapping campaigns. The three source survivors were checked with independent
payload-copy tests and2^32index-alias rejection; all three were killed. Two native
GC.KeepAlive removal survivors remain unobservable in this finite campaign and are not
declared harmless. The nearest/Fit arithmetic timeout mutants failed assertion checks
when compiled/replayed separately; their original timeout statuses remain preserved.
MCP object-depth regression killed the surviving depth-decrement mutant. Remaining
broader validation/race/diagnostic/equivalent-output candidates are documented, with
no complete mutation-oracle or exhaustive-fuzzing claim. Character-span configs require
their recorded LF source hashes; they are character offsets, not line numbers.

Actual final Windows Native AOT streaming hardware capture:

![Native waveform viewer](images/m4-native-waveform.png)

One million samples, an isolated25V spike, dense known envelope, amber unknown markers,
readable origin/offset/voltage labels and retained original pointer halo. The1122x712
image includes a1120x559native viewport. Visual inspection is not pixel-golden evidence
or a presentation-latency measurement; attribution and exact image hash are recorded.

## Remaining limits

- Windows native-child WebGPU remains Windows-only; Skia is the cross-platform adapter.
  Current Linux/Mac qualification and the precise locally executed scope belong in
  the final evidence, not historical M3 results.
- Finite binary64 cannot recover sub-ULP data already lost in supplied offsets. Origin
  remains separate; unrepresentable camera extents fail atomically. Snapshots with a
  different origin preserve relative camera/history when follow is suspended.
- The mapped format is uniform values-only f64, not a file-format ecosystem. Immutability
  against noncooperating native writers is a caller contract, especially on Unix.
- Streaming is a bounded finite acquisition, not a rolling ring or an out-of-core writer;
 100M tiny-block streaming throughput and unlimited retained reader memory are unqualified.
- Whole-app allocation/native resource telemetry, long endurance, arbitrary source
  mutation/device-loss recovery, multiple GPUs/windows, live DPI/touch, broad hardware,
  input latency and release packaging remain M7. Digital waveforms remain M5.
