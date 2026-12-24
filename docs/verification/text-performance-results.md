# Text qualification execution record — 2026-12-07 local time

Verdict and measured tables: [performance report](../performance/text-qualification.md).
This is Windows/Intel-UHD630 local rendering qualification. Raw UTC timestamps may
be dated2026-12-08. Base source revision9c7806c, branch `codex/text-performance`.
No production library implementation changed; the new work is qualification tooling,
benchmarks, CPU contract tests and documentation. No push/CI dispatch was performed.

## Executed checks

| Check | Actual outcome |
|---|---|
|Initial existing solution, physicalGPU+desktop opt-ins|457passed,0failed,0skipped|
|Final solution after tool/preview correction|470passed,0failed,0skipped; build0warnings/errors|
|Pure tool contracts|13passed; two CsCheck campaigns,500cases each, seeds564612072101/564612072102|
|Five-path full rendering|540round series,109757frames; independent raw/JSON cross-check passed|
|Untimed output comparisons|144comparisons;0pixels beyond2-level tolerance; maxerror1|
|BenchmarkDotNet ShortRun|2/2benchmarks completed,54.47seconds total; own2method runtime17.48seconds|
|NativeAOT tool publish|Succeeded, no warnings/errors; separateRID locks|
|NativeAOT quick preview|180series/1440frames, all five paths; manually inspected real window and closed normally|
|Native WM_CLOSE during AOT quick profiling|Exit0,180progress lines, results.json+final progress present; callback-drain evidence observed|
|Native CLI negatives|Five malformed option cases rejected with exit1 before native initialization|
|Summary helper|Compiled NativeAOT; analytical/self-tests passed; actual corrupted timing and undersampled JSON rejected with exit1|
|Native font notice|Published OFL notice SHA256 matches source; canonical normal locks unchanged after locked restore|

Manual visual verification used the real NativeAOT window: two readable engineering
text rows with Latin/Greek/Cyrillic and black background, matching the first256placement
preview. The first observation was occluded by another window; the target was raised
and then inspected. Preview is scaled to the client and is not the pixel oracle.
The144exported comparisons are unscaled physical targets. No screenshot is fabricated
or presented as a golden-image test.

## Coverage and mutation scopes

Coverlet+ReportGenerator final union:2637/5107lines **51.6%**,3051/4874branches
**62.5%**,17assemblies. This includes unexecuted native-tool/generated JSON code.
The existing16-assembly scope separately measured2627/3575lines **73.4%** and
2981/4460branches **66.8%**. These different scopes must not be compared as a code
coverage regression or improvement. The new pure Options/Workload/Metrics classes
measured7/7coverable lines and70/70branches,100% each; native process execution,
preview race interleavings, BenchmarkDotNet glue and standalone helpers were not
coverage-instrumented. Compact source line counts do not prove test quality.

Stryker5.2.0, two workers, completed scopes kept separate:

| Scope | Killed | Survived | No coverage | Timeout | Compile errors | Ignored | Reported score |
|---|---:|---:|---:|---:|---:|---:|---:|
|Existing GlyphAtlas|90|5|2|0|7|83|92.78%|
|Initial pure benchmark contracts|90|16|0|0|13|315|84.91%|
|Hardened pure benchmark contracts|102|4|0|0|27|427|96.23%|

The four final contract survivors change diagnostic messages that tests do not assert.
Earlier gaps in full-matrix selection, missing arguments and nonidentical randomized
pixel differences were addressed with five additional facts. Remaining GlyphAtlas
survivors/uncovered branches are retained, not labelled proved equivalent. Native
application initialization was excluded to avoid repeated Avalonia setup creating
false kills. No worker runaway occurred. Normal outputs were rebuilt after mutation;
GlyphTests25/25 and final contract tests13/13 passed. Scores are not added together.
No coverage-guided native fuzz campaign ran; randomized/property and malformed cases
are the executed bounded input campaigns.

## Review, refinements and source provenance

Simulated independent reviews checked workload equivalence, synchronous completion,
glyph positions, native font ownership, statistics and evidence. No external expert
participated. Accepted changes included truthful first-series/cold naming, separate
surface creation times, actual58glyph fixture IDs, explicit GPU-surface failure,
scoped GL metadata leases, shared native font identity and complete sample validation.

The initial full240-frame exploratory run was interrupted before the first dense
case completed. Its partial images/log remain separate and are not accepted timing
evidence. The bounded profile retained all workloads and three rounds; actual counts
are explicit. Adding native Skia text blobs prevented conflating a slow image adapter
with native Skia batching. Native-font coverage is a separately labelled reference.

A final source review found a preview-image disposal/late-publication race. The
native image could be disposed on detach after the compositor captured its reference.
The tool now serializes short publication/draw/disposal sections and rejects late
publication; it never holds that gate around benchmarking. This was a source finding,
not an observed crash. The full timing run's input hashes matched before/after.
The subsequent change is confined to preview lifetime in Program.cs; Runner.cs,
NativeTextFrame.cs and Contracts.cs stayed byte-identical. Final whole-solution tests,
NativeAOT quick/visual and close-during-run checks qualify the corrected wrapper.
Timed managed binary/source provenance and latest wrapper provenance are recorded
separately in `text-performance-evidence.json`. Do not relabel older timings as a
newly executed run of the corrected wrapper.

Known tool limitation: an exception after creating Runner's local preview but before
return can retain that snapshot until process exit. This minor failure-path cleanup
does not affect successful measurements. Cancellation/OS-session termination and
adversarial long-run shutdown races were not exhaustively tested.

## Reproduction and artifact scope

Start with the directory-checked commands in
[tool README](../../tools/TextPerformanceProbe/README.md). Full profile runs should
be serialized with builds, mutation and other benchmarks. Current raw run location
is the unique directory recorded in local `.text-run-path` (E: artifact root), with
`accepted-managed/{samples.csv,results.json,*preparation.json,*pixels.json,*.png}`,
`accepted-summary`, `bdn-results`, `final-coverage` and mutation reports. Large/raw
artifacts remain local; bounded summaries/hashes and reusable source are committed.

Using the checked existing `$run` from that README:

```powershell
if (-not (Test-Path -LiteralPath $run -PathType Container)) { throw 'Prepare the checked run directory' }
if (-not (Test-Path -LiteralPath $data -PathType Container)) { throw 'Run the full probe first' }
$summary = Join-Path $run 'summary'
if (-not (Test-Path -LiteralPath $summary -PathType Container)) { New-Item -ItemType Directory -Path $summary | Out-Null }
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release -- --filter '*RealTextBenchmarks*' --artifacts "$run/bdn-results"
dotnet test tests/ViewportForge.TextPerformanceTests -c Release --collect:'XPlat Code Coverage' --results-directory "$run/helper-coverage"
dotnet publish tools/TextPerformanceSummary.cs -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath="$run/summary.win-x64.aot.lock.json" -o "$run/summary-native"
& "$run/summary-native/TextPerformanceSummary.exe" --self-test
& "$run/summary-native/TextPerformanceSummary.exe" $data $summary
```

Create/verify output directories before invoking helpers. File-based SDK native helper
intermediates used the SDK's Windows temporary run-file cache; main build, coverage,
mutation, data and publish output were routed to E:. Free C:/E: space was checked at
startup. No process memory admission cap or RAM-based termination policy was used.
CI definitions add CPU-only contract tests; CI itself was not dispatched or qualified
as physical GPU execution. Other operating systems/hardware remain untested here.
