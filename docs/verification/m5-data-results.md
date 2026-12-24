# M5 digital data verification

Implemented copied canonical digital events, read-only canonical mapped records, and
64-event-leaf state-presence hierarchy. This is CPU storage/query evidence, not GPU
qualification or M5 acceptance closure. The caller owns the borrowed source lifetime.

## Execution

SDK: .NET 10.0.404, Windows x64. Source files frozen as LF with a single final newline.
Initial test-first missing API compilation failed with CS0246 for the intended new
types; this was compilation RED, not an executable assertion failure. Mapped tests
likewise failed for the missing MappedDigitalSource before implementation.

Final command (PowerShell; resolve the run path from the checkout):

```powershell
$run = Get-Content -LiteralPath '.run-path'
if (!(Test-Path -LiteralPath $run -PathType Container)) { throw 'Missing artifact run' }
dotnet test tests/ViewportForge.DataTests --artifacts-path "$run/m5-data-build" --no-restore --collect 'XPlat Code Coverage' --results-directory "$run/m5-data-coverage-lf"
```

Result: 54 passed, 0 failed, 0 skipped (whole Data test project, including 9 digital
tests). Coverage artifact: m5-data-coverage-lf/3280bfda-83d4-451e-8eb0-01d6b818ccbe/coverage.cobertura.xml
under E:/Artifacts/ViewportForge/windows-x64/m5-20261206-014601.
Digital source coverage: 89/89 lines and 135/136 branches (100% / 99.26%).
The unsupported big-endian host rejection branch was not executed. Coverage counts
include compiler record-generated classes in the digital files as reported by Coverlet.
Raw driver/native metadata and mapped resident-page allocations are unmeasured.

CsCheck seed 5646120601001, 120 generated cases with 30 ranges each, compares exact
presence and transition counts to an independent linear/tick oracle. Additional tests
cover duplicate chains reverting to the held state, all four masks, bit63, full Int64
extent, empty and boundary ranges, malformed masks/order/length/metadata, copied
ownership, mapped native-read/disposal races, and idempotent disposal. Warmed repeated
queries measured exactly 0 allocated bytes on the calling thread; an escaping 1024-byte
allocation is the positive control. This is bounded randomized validation, not proof.
Mutation campaigns and their limitations are recorded below; acceptance remains with the parent.

## Frozen production SHA256

- DigitalSources.cs: 4F0DFB45614D5F3DD8CA5B2849ED9E6BA96AA58A5044E00935D26176E5AC432A
- DigitalMappedSource.cs: ADAE84F48EE6B8247207871EF07A95FE43A646560E560D3EBAB18DA4A0B8A5E5
- DigitalEnvelopeIndex.cs: AA0F996F968B3CA7C40E4D15DB47795BC46AD6081AC62D6AD871CA09152389B7

Mapped values are canonical little-endian 32-byte records; writable sharing is excluded
by the source's FileStream contract. External filesystem mutation outside that sharing
contract is not qualified. The index deliberately borrows its source and never disposes
it; calls after source disposal fail explicitly. Finalizer-only cleanup is retained but
was not forced under GC as an acceptance test.

## Mutation and final regressions

Stryker.NET5.2.0, pinned SDK MSBuild.dll10.0.404, two workers and5000ms additional
per-test timeout. Portable config: m5-data-stryker-config.json, all three complete
Digital source files. The first run captured56tests (including the independent
reviewer's two extreme-range theory cases) and scored86.69%:255killed,41survived,
25timeout,2no-coverage,14compile-error,40block-filter ignored;666analog mutants
excluded. It took4m19s. This historical score is not added to the final score.

Survivor inspection prompted DigitalMutationTests: copied inclusive single-tick
extent, exact first held state, mapped nonzero copy offset, and a sparse64-bit
presence oracle across16distinct hierarchy leaves. These supplement the random
8-bit oracle whose saturated summaries could hide incorrect tree child selection.
After adding them, the full Data suite passed58/58,0failed,0skipped. Final coverage
remains89/89digital lines and135/136branches. Coverage artifact:
m5-data-coverage-mutation-regressions/13adda06-50ff-4658-8253-36b9a813ee38/coverage.cobertura.xml.

Final same-scope campaign:89.78%,259killed,31survived,31timeout,2no-coverage,
14compile-error,40block-filter ignored and666excluded analog mutants.321mutants
were actually tested. Elapsed8m33s. Timeout outcomes are not asserted to be kills.
No-coverage mutants391/392 are unsupported big-endian diagnostics. Mutants changing
sparse hierarchy children and copied first/inclusive or mapped copy-offset behavior
were detected by the added regressions.

Remaining survivors are explicitly open limitations: constructor validation of a
contract-breaking custom source; summary allocation size/performance (294/297);
loop forms that add no effective work (302/318/401); diagnostic strings; maximum
one-billion count boundary not allocated in tests; aligned-zero mapping offset399;
GC.KeepAlive/disposal/finalizer safeguard removals; and some equivalent or unproven
range/search forms (329/344/346/353/360/362/375). Equivalent behavior is an inspection
candidate, not a proved classification. No additional production bug was found.
The31timeouts were not individually rechecked, so they limit mutation conclusions.
No mutation worker runaway was observed or stopped.

Exact run command, from src/ViewportForge.Data after checking the checkout and run
directories exist:

```powershell
$run=Get-Content -LiteralPath '../../.run-path'
if(!(Test-Path -LiteralPath $run -PathType Container)){throw 'Missing run'}
$sdk=Join-Path $env:ProgramFiles 'dotnet/sdk/10.0.404/MSBuild.dll'
if(!(Test-Path -LiteralPath $sdk -PathType Leaf)){throw 'Missing pinned SDK'}
$env:MSBUILD_EXE_PATH=$sdk
$env:MSBuildEnableWorkloadResolver='false'
dotnet stryker --config-file ../../m5-data-stryker-config.json --output "$run/m5-data-mutation-regressions" --skip-version-check
```

Reports and console log are under the run path as m5-data-mutation-regressions/
and m5-data-mutation-regressions-console.log. Reports/session output are isolated;
Stryker's initial build uses the normal project bin/obj paths. There was no assembly
restore warning in the data log. Normal outputs were nevertheless rebuilt explicitly:

```powershell
if(!(Test-Path -LiteralPath 'tests/ViewportForge.DataTests' -PathType Container)){throw 'Use checkout root'}
dotnet build tests/ViewportForge.DataTests --no-restore --no-incremental
dotnet test tests/ViewportForge.DataTests --no-build --no-restore --logger trx --results-directory "$run/m5-data-normal-post-mutation"
```

Rebuild passed with0warnings/0errors; normal post-mutation58tests passed,0failed,
0 skipped. The local TRX filename is omitted.
Frozen production hashes above remained unchanged throughout both campaigns.
