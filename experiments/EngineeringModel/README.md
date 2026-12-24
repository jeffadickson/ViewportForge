# Engineering model decision experiment

This is a bounded M2/M3/M4 vertical-slice experiment, not milestone closure or a
production backend contract. No Avalonia, Skia or WebGPU dependencies enter this project.

## Reuse assessment

ScottPlot 5 Signal/SignalConst is an existing candidate for large uniform signals:
https://scottplot.net/cookbook/5/Signal/ (consulted 2026-12-03). It is preferable when
a complete plotting component satisfies the product. No specific ScottPlot release
was qualified or installed here; its rendering facilities do not establish the exact
caller-owned, renderer-independent interval and unknown-count contract of this trial.
This small custom model isolates that contract for the already-approved experiment.
It does not justify constructing an entire plotting framework. BCL arrays, Span and
Math suffice; no custom allocator/pool is necessary for immutable ownership.

## Numerical and ownership contract

World X uses uniform sample indices, not physical timestamps. Camera1D subtracts its
double center before scale/cast by adapters. Input double ULPs remain irrecoverable;
this is not arbitrary-precision time. Positive drag moves the data right. Cursor zoom
preserves the selected world point within double rounding. Invalid finite inputs,
nonpositive scale/viewport/factor and overflow are rejected without modifying state.
Commands are immutable typed values; there is no registry or MCP adapter in this slice.

UniformWaveform copies input, permits NaN as unknown, rejects infinity, and is immutable.
WriteEnvelope partitions [start,end) into B=min(length,output.Length) exact disjoint
integer intervals using 64-bit products and floor division. Each interval preserves
all known extrema and counts unknown samples. All-unknown extrema are NaN; an adapter
must not join across unknown gaps merely because a bucket also has known extrema.
Per-bucket unknown counts do not reconstruct the locations of unknown subintervals.
There is no raw sample lookup, streaming mutation, mmap, digital-event or SIMD path.

Owned raw doubles cost 8N bytes. Summaries contain two doubles and one int (24 bytes
including struct alignment), about 2*ceil(N/64) nodes: about 8.75N payload bytes total.
StorageBytes reports array payloads only, excluding CLR headers and temporary list.
One query scans at most 126 boundary samples per bin, then aligned binary summaries.
It allocates no managed memory. Construction retains the copied raw array and O(N/64)
summaries; failed construction publishes no object. 100M inputs are optional and not
part of mandatory tests; their payload is approximately 875MB, plus caller input.

## Executed checks

`dotnet test tests/ViewportForge.EngineeringTests --nologo --collect:'XPlat Code Coverage' --results-directory E:/Artifacts/ViewportForge/engineering-slice-20261203`

2026-12-03: 13 passed, 0 failed, 0 skipped; Coverlet line 118/118 and branch 48/48. The line count increased with readable formatting; scope remains this model.
Coverage scope is only this model, not native rendering or UI. Tests include an owned
1,000,003-sample spike/NaN snapshot; all 33,153 nonempty intervals of 257 samples;
500 randomized subranges with seed 0x5646; CsCheck generated lengths (seed 5646120312345, 1000 iterations); malformed and
overflow cases; and zero steady-state allocations over repeated queries. Coverage is
not proof of numerical correctness. Mutation testing is handled by the parent trial;
final report is recorded below. Dafny bounds/progress proof was considered, but
`Get-Command dafny` found no installed verifier; no formal verification is claimed.
Initial tests were written before model implementation and observed missing-API compile
failures. No behavioral red phase was recorded for the initial implementation.

The large-epoch camera property runs CsCheck exponents 20..50 with seed
5646120398765 and 100 generated cases, each with 100 pixel/world probes using a
Random seeded by exponent. Center is 1.25*2^exponent, scales are powers of two
2^-10..2^10, and nearby representable world points differ by integer ULPs. Sterbenz
subtraction and exact power-of-two scaling justify one world ULP for roundtrip;
pixel roundtrip tolerance is worldULP*scale plus one ULP at viewport width1024.
This covers the stated nearby-domain experiment, not all finite double inputs.
Deep odd-sized hierarchy reference tests use seed0x123456 and16385 samples.

Final coverage XML: E:/Artifacts/ViewportForge/engineering-slice-20261203/37fdf435-41b1-4d08-9649-875b84383ae6/coverage.cobertura.xml
Model SHA256: AA1CE18D0F0F6EF82C7415E3CA62B1569C606DEFA04F6E20403AB23F846D5DF2
Tests SHA256: 6FCAD1CC98B8993813B07E0069EB658F729D2469B28261CF508B9EEF23E13BB6

Run mutation from experiments/EngineeringModel, after verifying that directory and
CODEX_ARTIFACT_ROOT (default E:/Artifacts) exist; create a unique checked run folder:
`dotnet stryker --config-file ../../engineering-stryker-config.json --output <run-folder>`.
The configuration explicitly selects only EngineeringModel and EngineeringTests,
with concurrency2 and pinned Stryker.NET5.2.0. Root solution-context invocation cannot
combine explicit test-project selection. An explicit net10.0 property in the test
project is necessary for this tool's build analysis.

Final model-only mutation execution (2026-12-03): 164 created,16 ignored by Stryker's
block-covered filter,148 tested;122 killed,18 survived,8 timeout,0 errors; score87.84%.
Report: E:/Artifacts/ViewportForge/engineering-mutation-20261204-052242/reports/mutation-report.json
Elapsed2m44.920s. Initial run84.46% led to exact-storage and malformed-boundary tests,
which killed five further mutants. This is not a claim that all meaningful mutations
are detected. Surviving IDs8/15/22/26/28/30/37 remove validation whose invalid values
still fail later at another public boundary. IDs113/114/117/125/126/127/129/132/134
change range decomposition/boundary scanning and may degrade cost while preserving
extrema; timing assertions were not added as correctness tests. ID142 changes signed
to unsigned shift of a nonnegative block index. ID82 changes the odd-node carry's
source index; current queries never select an incomplete final coarse block, so that
summary is unused. These are source-inspection dispositions, not formal equivalence
proofs; performance mutation sensitivity remains unmeasured. Eight timeout mutants
count as detected by the tool; they are not reported as assertion kills.

Stryker warned that its output assembly restore was file-locked after both runs.
After the final run, executed `dotnet build tests/ViewportForge.EngineeringTests
--no-restore --no-incremental --nologo` (zero warnings/errors), then `dotnet test
tests/ViewportForge.EngineeringTests --no-build --nologo`:13passed,0failed,0skipped.
This rebuilt the normal assembly before handing control back to other agents.
