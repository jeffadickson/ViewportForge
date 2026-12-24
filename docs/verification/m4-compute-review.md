# M4 simulated GPU and numerical verification review

This simulated engineering review was performed by a Codex agent. No real external
expert participated. The waveform numerical review was independent of the original
controller implementation; this reviewer subsequently implemented the accepted nearest/Fit fixes. The same reviewer implemented the separate GPU experiment,
so the GPU portion is explicitly a self-review, not an independent GPU code audit.
The review combines source inspection, independent regression references, seeded commands
and actual Windows execution. The Intel UHD 630 run is physical hardware execution;
the review perspective remains simulated.

Traceability: `VF-M4-VIEW-001` covers the controller checks, `VF-M4-DEMO-001` the command-state review, and `VF-M4-COMPUTE-001` the independent experiment. These remain Draft in the [real StrictDoc source](../requirements/m4.sdoc); this review does not change acceptance status.

## Findings and dispositions

1. **Snapping could publish infinity.** Offsets `[1, 2]`, values `[0, 1]`,
   `Pan(width/2, 0)`, `Zoom(anchor=0, factor=1e308)`, then `SnapCursor(0, 0)`
   returned Success with an infinite physical X. Root added finite snapped-position
   validation. The preserved `SnapOverflowCannotPublishNonfiniteCursor` regression
   failed before the fix and passed afterward.
2. **Opposite finite offsets corrupted clipped interpolation.** Preserve a normal camera
   while replacing its source with offsets `[-double.MaxValue, +double.MaxValue]` and
   values `[-1, 1]`. The subtraction `x1-x0` overflowed, placing a symmetric trace at
   Y=95.4545 instead of the independent analytical Y=50 reference in a 100-pixel view.
   Root added overflow-safe ratios and interpolation. The retained-camera regression
   passed afterward.
3. **Rounded distances and rounded midpoints can choose the wrong sample.** At query
   `-.5`, endpoints `[-MaxValue, +MaxValue]` produced equal rounded distances and chose
   the wrong endpoint. A preliminary midpoint-only fix then failed offsets
   `[epsilon, 6*epsilon]`, query `3*epsilon`: distances are exactly 2 and 3 epsilon.
   The final allocation-free predicate compares with an exact midpoint represented by
   its rounded value and a magnitude-ordered FastTwoSum residual. Genuine ties choose the right endpoint.
   Both failing counterexamples remain in `PropertyTests.cs`.
4. **GPU floating min/max flushed subnormals.** The physical GPU fixture initially lost
   subnormal extrema. The separate experiment now reduces monotonic IEEE binary32 integer
   keys and classifies NaN bits explicitly. This qualifies the tested binary32 extrema
   and unknown-count reduction; it does not qualify GPU floating arithmetic or f64 data.
5. **Full GPU upload did not beat CPU SIMD.** Final p50 values for 100k/1M/10M samples:
   GPU full upload/dispatch/readback 0.7048/3.2022/41.2948 ms; CPU SIMD
   0.3539/2.2023/15.1447 ms. Resident results have a different scope. Keep CPU as the
   production default; do not infer a general GPU speed advantage.

Root's separate collapsed-camera, one-pixel unknown-marker and offscreen dense-range
regressions are not claimed as new findings from this reviewer. They remain in
`ControllerTests.cs`.

Root additionally identified an initial-fit scale defect: the fixed 1e-9/DC-relative floor
hid nonconstant tiny signals and small variations on large DC offsets. Our red fixtures
measured zero trace height at amplitude 1e-300 and only 18.18 pixels at amplitude 1e-10
in a 100-pixel view. Fit now uses the actual nonconstant range with 10% padding;
representability alone can enlarge a subnormal/coarsely centered view. The zero/nonzero
constant fallback is separate. Overflowing padding/extents reject atomically. Tiny
signals now span more than 90% of the test viewport, with constant subnormals centered.

The final transform uses magnitude-ordered FastTwoSum. The private helper contract is
`a+b = 2*midpoint + residual` in exact real arithmetic, with finite outputs for finite
endpoints. A classic TwoSum intermediate-overflow fixture failed this contract before
the correction; no additional public selection failure was observed for that fixture.
A private-helper reflection test checks the contract without introducing a production
test API; reflection and BigInteger are absent from the production path.
[Boldo, Graillat and Muller, Theorem 5.1](https://perso.lip6.fr/Stef.Graillat/papers/a4-boldo.pdf)
provides the primary-source overflow result for magnitude-ordered FastTwoSum.
[Shewchuk's research](https://www.cs.cmu.edu/~quake/robust.html) provides the established
error-free-transform background. No third-party source file or dependency was imported.
This domain comparison is not a new arbitrary-precision arithmetic subsystem or a
formal proof. Only the named tests and platforms were executed here.
## Numerical and command checks

`PropertyTests` contains 75 seeded sequences of 60 commands (seed `564612051210`),
malformed-command atomicity, nearest unknown and duplicate samples, owner-thread checks,
snapshot replacement/follow/reset, and finite voltage extremes from epsilon through
8e307. The exact nearest oracle converts each represented binary64 value into a
BigInteger count of units of 2^-1074. It compares distances without floating subtraction
and checks both InspectCursor and SnapCursor: 160 seeded finite triples, 100 rounded
midpoint triples with adjacent ULPs, and six fixed cases; seeds
`564612051300` and `564612051301`.

A separate executable proof also checked six same-sign sum-overflow cases against that
BigInteger oracle: endpoints `(.75*MaxValue, MaxValue)`, query `.875*MaxValue` and its
adjacent ULPs, plus the negative counterpart. All passed. Its source/log remain under
`<run>/waveform-verify/midpoint-proof`. These extra executions do not count as Coverlet
coverage or mutation coverage.

Raw and dense preparation use an assertion-free NoInlining allocation helper and a
retained escaping-allocation control. Some combined cold runs with 40 warm preparations
reported 4056 bytes; isolated and coverage runs reported zero. Explicit warmup was
increased to 256 preparations. The final 45-test coverage run passed both strict-zero
checks. No tolerance or retry was introduced; the initial observation was not established
as a per-frame product allocation defect.

## GPU verification boundaries

The complete experiment evidence is in `experiments/ReductionProbe/verification-results.md`
and adjacent benchmark JSON, coverage and source hashes. Timings include completed queue
and compact result mapping/copy, with upload and resident scopes separate. No framebuffer
readback, GPU timestamps, monitor presentation/input latency, f64 GPU precision, physical
Linux/macOS, 120 Hz, or native-driver-fault guarantee is inferred. Ambient workstation
contention was not controlled; measured tails are retained.

The final boundary pass also preserves three isolated adjacent-value fixtures separated
by NaN: ±1e12 next-representable values and an epsilon pair. They initially lost one of
two known circles at the half-open lower viewport edge. Fit now pads the rounded-center
required span as well, advancing one representable span when subnormal multiplication
would remove that padding. All three retained regressions pass. Duplicate time offsets
retain both known samples, and unrepresentable time/voltage fits reject constructor,
following replacement and reset without partial state publication.

The original owner-thread test used Task.Run, which can run on the same pool thread after
its caller awaits; root's first qualification run exposed that test defect. The corrected
test uses a dedicated Thread, asserts its ID differs, and asynchronously awaits a TCS.
This was a test-harness issue, not evidence of a controller ownership failure.
## Final waveform coverage and mutation

The frozen Release coverage run passed 45 tests with zero failures or skips, including
the final nearest/Fit implementation and both raw/dense strict-zero allocation checks.
Waveforms coverage is 166/167 lines (99.40%) and 296/316 branches (93.67%). Controller is 99.15% line/93.37% branch; JSON helper is 100% line/branch. Coverage
includes generated record members; other assemblies are excluded from those percentages.

The first mutation campaign was explicitly interrupted after the rounded-midpoint
counterexample: 688 generated, 32 compile errors, 22 no-coverage, 37 ignored and 597
otherwise testable mutants. It has no completed score and is not a successful campaign.
Its log is preserved.

The completed broad campaign used the superseded classic-TwoSum/old-Fit snapshot:
704 generated; 432 killed, 169 survived, one timeout, zero runtime errors;
30 no-coverage, 34 compile errors, 38 ignored; tool score 68.51%. This is historical
coverage of the original controller/parser scope, not final qualification of corrected
nearest/Fit routines. Controller source SHA256 was
`E23893F7E0C490C59658ACDB10CC6CD8BCC8F1C845C158F7B3CBF0961E7177AC`;
parser source SHA256 was
`5D1D6F4060DA7F1525D4DD0D7929D93C280F6517D32214DD1BBC899D28B8DD23`.

Broad-campaign survivor triage is intentionally conservative: 13 parser description
strings, six grid-only changes and one exception-message change are presentation or
diagnostic gaps. Another 23 parser survivors remove or rename serialized state fields;
these are semantic contract test gaps despite 100% parser line/branch coverage. Two
parser control/guard mutations remain equivalence/validation candidates. The remaining
124 controller survivors include revision/history, boundary admission, pan/box transforms,
unknown annotations, clipping and validity conditions; they are not dismissed as cosmetic.
Some may be equivalent under supported inputs, but exhaustive equivalence was not proved.
The single timeout changed the dense-bin iterator from `x++` to `x--` (mutant 382).
It was detected by the tool timeout; no general memory cap or manual process termination
was imposed. Detailed raw dispositions remain in the run's JSON report.

The final targeted campaign uses only nearest-selection/midpoint/residual helpers and
Fit, with Stryker 5.2.0, two workers, Release, pinned SDK MSBuild.dll and isolated E: bin/obj.
Source/test files were normalized to LF and one final newline before freezing.
Stryker ranges are character offsets, not line numbers, per its
[official configuration reference](https://stryker-mutator.io/docs/stryker-net/configuration/).
The final ranges are `{12626..13845}{15868..17360}`. Controller SHA256 is
`6151F95384384E02874C20A8E02EE614C9C88C2C9488C9603BE45252B360C12E`.
The report-embedded source hash matches the file hash, and all captured source/test/config
hashes match before and after the campaign.

Final accounting: 720 whole-project mutants generated before filtering; 69 tested;
59 killed, eight survived, two timeout, zero runtime errors or uncovered mutants;
34 global compile errors before filtering; 617 ignored by scope/block filters.
The tool score was 88.41%. This is the final nearest/Fit scope, not a replacement score
for every waveform or serialized-command behavior. Exact hashes, counts, scope and
survivors are in [m4-waveforms-evidence.json](m4-waveforms-evidence.json).

The eight survivors comprise: equivalent magnitude tie ordering; singleton step choices
whose NaN intermediate remains unused behind the valid fallback; constant midpoint
calculation; an apparently redundant raw-range term already dominated by padded required
range in tested cases; two allowed constant-view fallback policies; and exception text.
No exhaustive equivalence proof is claimed. The earlier duplicate-offset, rounded-center
visibility and Fit rejection gaps now have concrete behavioral regressions.

Timeout mutants 489 (`midpoint=sum*2`) and 490 (subtracting the residual error) have no
reported tool cause. Their statuses remain Timeout. Separate copied-source, compiled
replays each ran the existing independent dyadic contract test and failed assertions in
about 0.2 seconds as expected. These replays confirm test detection without rewriting
the original statuses or claiming the campaign's timing cause was diagnosed. Sources,
projects and logs remain under `<run>/waveform-timeout-replay/{489,490}`.

The initial focused run before the final half-open-padding fixtures completed with
53 killed, ten survivors and two uncovered mutants (81.54%). It is superseded for final
Fit acceptance; its report is preserved. No historical or aborted score is combined
with the final score.

Exact command forms executed from the checked checkout/run directories were:

```powershell
$run=Get-Content -LiteralPath .run-path
if(!(Test-Path -LiteralPath $run -PathType Container)){throw 'Missing run directory'}
$waveforms=Join-Path (Get-Location) 'src/ViewportForge.Waveforms'
if(!(Test-Path -LiteralPath $waveforms -PathType Container)){throw 'Missing source directory'}
dotnet test tests/ViewportForge.WaveformTests -c Release --artifacts-path (Join-Path $run 'waveform-verify/build') --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'waveform-boundary-final-coverage')
$env:MSBUILD_EXE_PATH=Join-Path (Split-Path (Get-Command dotnet).Source) 'sdk/10.0.404/MSBuild.dll'
$env:UseArtifactsOutput='true'
$env:ArtifactsPath=Join-Path $run 'waveform-boundary-mutation-build'
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS='0'
Push-Location -LiteralPath $waveforms
try { dotnet stryker --config-file ../../m4-waveforms-nearest-stryker-config.json --configuration Release --output (Join-Path $run 'waveform-boundary-mutation') }
finally { Pop-Location }
```

These paths identify the preserved run, not permission to overwrite it. Use a new checked
run directory when reproducing. Effective E: bin/obj paths were observed. Buildalyzer
reported target-framework fallback and a NuGet-restore retry, then succeeded; no assembly
restoration warning occurred. An isolated normal Release coverage build passed for the same unchanged source hash.
Tool versions: SDK 10.0.404, runtime .NET 10.0.15, xUnit 2.9.3, CsCheck 5.0.1,
Coverlet collector 6.0.4, Stryker 5.2.0. Native AOT, desktop and Linux results are recorded
by the integrating agents; they are not represented as executions by this reviewer.
No commit, push or CI dispatch was performed by this reviewer.
