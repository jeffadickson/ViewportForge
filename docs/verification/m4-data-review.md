# M4 data review and 100M qualification

Reviewed 2026-12-05 against the uncommitted M4 source tree. This is an agent review
using **simulated .NET runtime/ownership and EDA numerical perspectives**, not real
external experts. The storage implementation author performed this review; it is
not an independent external code review. The numerical file-scan oracle is an
independent implementation which does not call AnalogReduction or the hierarchy.
Final source hashes are in `data-large/qualification-source-hashes.json`; bounded
test/coverage/report provenance is in `data-final/final-evidence.json`.
Exact commands, runtime details and full raw reports are retained in
the active `.run-path` directory, under `data-large` and `data`.

## Findings and dispositions

| ID | Perspective | Finding | Disposition at review |
|---|---|---|---|
| DATA-R01 | Runtime | Bounded admission limits active/queued copies, but does not cap retained block metadata. One-sample appends can grow Blocks/Starts/tree up to maxSamples; rebuilding metadata on every append is quadratic over the acquisition. | Fixed: optional maxRetainedBlocks=65536, validated from 1 through 65536; worker rejects before reducing/building metadata. The original executable reflection tests failed before implementation and were converted to typed tests. Retained snapshots and future capacity failures preserve committed data. Final isolated suite:38/38 passed. |
| DATA-R02 | Runtime | Caller retention of immutable snapshots retains their blocks and their version-specific tree/starts metadata. The producer cannot bound the number of external readers. | Documented caller ownership constraint. Dispose stale snapshots; do not describe a bounded queue as an aggregate process-memory bound. |
| DATA-R03 | Runtime | Memory-mapped payload bytes and managed summary payload bytes do not measure native mappings, resident pages, GC headers or whole-process allocations. | StorageBytes documentation and probe report state these exclusions. WorkingSet64 is reported separately and is not native allocation accounting. |
| DATA-R04 | Runtime | A source must outlive a borrowing AnalogEnvelopeIndex. Full aligned index queries may use only summaries after source disposal, while edge queries need the source. | Existing documented lifetime contract; no promise that every query throws after borrowed source disposal. Mapped native reads hold a read lock; Dispose holds the write lock. An explicit finalizer releases the acquired pointer reference if disposal was omitted; DATA-R08 records the required explicit keep-alive guard for active native operations. |
| DATA-R05 | EDA | Float64 min/max/unknown summaries are exact for the stored values, not for an underlying ideal analog signal. Uniform offsets use actual rounded index*interval; LowerBound searches those values. | Accepted numerical convention. Relative offsets and TimeOrigin remain separate; duplicate nonuniform offsets preserve source order. NaN is unknown, infinity is rejected, zero extrema are +0. |
| DATA-R06 | EDA/runtime | Portable Native AOT used two double vector lanes, while this host's JIT used four. Concurrent build/mutation work and wide short-run confidence intervals affect timings. | Record widths and context. Do not generalize a speedup or compare the two modes as identical ISA experiments. |
| DATA-R08 | Runtime | The mapped finalizer releases native pointer ownership without taking the read gate. JIT object liveness may end before a native pointer operation completes; ordinary field use is not an explicit keep-alive contract. | Fixed: GC.KeepAlive(this) follows native reads/copies in finally after releasing the read gate. This establishes explicit receiver liveness through the native borrow. Preventive finding, no reproduced crash; finite retirement tests are not a proof of all finalizer schedules. |
| DATA-R09 | Runtime | Snapshot CopySamples used checked(start+length), returning OverflowException for a malformed long.MaxValue start instead of the boundary argument error. | Fixed with subtraction-based bounds validation; malformed negative/overflow/outside-empty ranges preserve destination. Regression failed with OverflowException before the fix and passes afterward. |
| DATA-R10 | Runtime | Streaming summary bytes omitted the cached40-byte AnalogBucket retained by each block. | Fixed by counting40 bytes per block; one-sample fixture now independently expects160 summary payload bytes (was120), excluding headers. |
| DATA-R07 | Runtime | No physical Linux/macOS mmap retirement qualification, file-mutation protection against arbitrary native writers, process-wide native allocation accounting or formal partition proof was run. | Explicit limitations. The mapping contract requires an immutable file; ordinary managed writers are excluded by FileShare.Read on the qualified Windows run. Dafny was not available through Get-Command. |

The separate waveform/controller review reported avoidable multiplication overflow,
missing detailed unknown markers, collapsed camera bounds, data-frame readiness and
selection-state visibility. Root owns their fixes and final dispositions; this
review does not claim their closure.

## Representative 100M evidence

`tools/AnalogDataProbe` writes an 800,000,000-byte little-endian float64 file using a
65,536-double buffer, not an 800MB caller array. Fixture v1 has +1e6 at Count/3,
-1e6 at Count/2, and 102 NaNs at the documented fixed/periodic indices for 100M.
A separate sequential FileStream scan independently computes the full summary and
all 4096 Int128-partitioned bins. Both scalar-built and SIMD-built indexes match all
bins, full summary and additional direct-file boundary/spike intervals exactly.
Each index reports 75,000,168 summary payload bytes. This is a mapped static-data
qualification, **not** a 100M tiny-block streaming throughput qualification.

The original managed generation run recorded generation 4576.8042ms, independent
oracle 615.7090ms, mapping/validation 460.5407ms, scalar build 545.3015ms and SIMD
build 348.0276ms. These are single-run observations, not benchmark speedup claims.
See `data-large/analog-report.json` and `managed-100m.log` for that run.
Final repeat reports use count/runtime-specific filenames:
`analog-managed-100000000-reuse.json` and `analog-aot-100000000-reuse.json`.

Each final probe performs 1000 moving one-eighth-source queries with 4096 output
bins, recording p50/p95/p99/worst. The assertion-free NoInlining measurement uses
caller-owned output/timing arrays and records **zero managed current-thread bytes**
for both indexes. An escaping byte-array control measures 152 bytes. Query code is
the same for scalar-built and SIMD-built indexes; only their construction differs.
All timings exclude GPU upload, rendering, queue completion and presentation.
Process WorkingSet64 is approximately 0.96–0.99GB while retaining both indexes; it
is a whole-process working set observation, not a resident-byte ownership bound.

## Short BenchmarkDotNet results

BDN 0.15.8; SDK10.0.404; runtime10.0.15; Intel Core i5-10505; x64 RyuJIT AVX2,
256-bit vectors. ShortRun has one launch, three warmups and three measured
iterations. All six benchmarks completed; reports show zero managed allocation.

| Operation | 1M samples mean | 10M samples mean |
|---|---:|---:|
| Scalar full reduction | 3614.6us | 34241.6us |
| SIMD full reduction | 1919.8us | 19596.7us |
| Exact visible 4096-bin query | 565.9us | 1572.5us |

Only scalar-versus-SIMD full reductions are comparable workloads (observed ratios
0.53 and0.57). The raw report was generated with --join; its cross-class query
ratios are **not meaningful comparisons** and must not be used as speedup evidence.
Short-run confidence intervals are wide. Reports and raw log live under
`data-large/bdn` and `data-large/bdn-data.log`. BDN uses C: build scratch despite E:
report routing; C: had 141GB free at startup. No process memory caps were imposed.

## Reproduction and verification scope

The reusable probe README contains directory-checked commands. Commands run:

- `dotnet build tools/AnalogDataProbe -c Release --no-restore` (zero warnings/errors).
- `dotnet run --project tools/AnalogDataProbe -c Release --no-build -- <run>/data-large 100000000 1000`.
- `dotnet publish tools/AnalogDataProbe -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -o <run>/data-large/aot`.
- Final publish/build/restore used isolated `--artifacts-path <run>/data-final/aot-build` or `probe-build`; normal `--locked-mode` restores afterward left canonical probe/Data lock SHA256 hashes unchanged.
- Native probe with `100000000 1000 --reuse`; separate AOT RID locks exist in both projects.
- `dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release -- --filter '*Analog*' --join --artifacts <run>/data-large/bdn`.
- Invalid count and truncated reuse-file negative probes; final tools return clean exit1 with explicit error diagnostics.
- Retained-budget RED: `dotnet test tests/ViewportForge.DataTests -c Release --artifacts-path <run>/data-budget-red --filter FullyQualifiedName~RetainedBlockBudgetTests` (two failing API-presence assertions before implementation).

Final LF-normalized source passed38/38 tests in isolated Release outputs. Coverlet
measured247/258 lines (95.73%) and242/244 branches (99.18%); raw report:
`data-final/coverage-lf/d7e0e1db-6d1c-4722-b390-39f25d7eaa26/coverage.cobertura.xml`.
Coverage excludes the probe and benchmarks. Release optimization changes sequence
point scope; do not compare this percentage as equivalent to the earlier Debug scope.
Additional tests challenge real commit-boundary cancellation/disposal while a hook
deliberately ignores cancellation, recovery after rejection, invalid custom counts
and known0/64/65-sample hierarchy payload sizes. The hook now runs after preparation
immediately before the publication lock; only the commit guard may publish.

Baseline Data coverage was collected by the streaming agent before the two new RED
budget tests: 28/28 passed;300/312 lines (96.15%),228/232 branches (98.27%). Those
numbers describe that earlier Debug baseline, not the final Release scope or the probe and
benchmark source. Randomized reduction/range tests use replay seeds5646120509001
and5646120509002; mapped retirement and malformed-input tests are finite scenarios,
not race proofs or exhaustive fuzzing. Root owns final Stryker counts. The initial mutation campaign finished before
these fixes; final targeted campaigns and requirement closure need separate evidence. Shared Debug test-output collisions occurred when attempting the RED test
while Stryker held its instrumented assemblies; isolated Release artifacts then
executed the RED tests. Rebuild ordinary outputs after mutation before regression.
