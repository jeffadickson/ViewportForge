# M5 mapped digital qualification

2026-12-06 Windows x64, SDK 10.0.404, .NET 10.0.15. Bounded machine-readable
results, binary SHA256s and current source hashes are in `m5-large-data-evidence.json`.
Base revision is recorded there; M5 source changes were uncommitted. The data agent
normalized source CRLF to LF after the binaries were built, without semantic changes.
Bulk files/logs remain at `E:/Artifacts/ViewportForge/m5-digital-probe-20261206-094825`.
No commit, push or CI dispatch was performed by this probe task.

## Exact oracle and managed/AOT execution

Managed and Native AOT each passed at 1,000,000 and 100,000,000 canonical transitions.
Width is eight; tick origin is `long.MinValue`, one tick per event, with inclusive last
tick `long.MinValue + count - 1`. The 100M fixture is exactly 3,200,000,000 bytes.
Generation and the independent sequential file decoder use at most 65,536 records
per buffer. No 100M event array is allocated. The scanner verifies every tick/mask
against the formula, including during reuse. It independently computes leading value,
transition count and OR-of-presence for all four states over the full extent and all
4,096 exact integer-partitioned time bins. Narrow windows at ticks 0/31/37/63/64/65535,
the midpoint and final tick check pulses and boundary behavior; exact UpperBound/event,
empty and out-of-extent lookups are checked too. These are finite fixture checks.

Each timing sample performs 4,096 exact queries over a panning one-eighth extent,
after 100 warmups. Timings are CPU data queries, excluding geometry, GPU submission,
completion, presentation and input latency. Shared workstation contention was uncontrolled.

| Runtime | Events | p50 ms | p95 ms | p99 ms | Worst ms | Current-thread bytes |
|---|---:|---:|---:|---:|---:|---:|
| Managed | 1M | 4.6924 | 6.7377 | 10.4413 | 12.8353 | 0 |
| Managed | 100M | 9.9093 | 11.9016 | 13.1470 | 13.8853 | 0 |
| AOT reuse | 1M | 6.3659 | 8.6787 | 11.9161 | 14.5865 | 0 |
| AOT reuse | 100M | 14.3195 | 17.8695 | 24.5777 | 36.6630 | 0 |

All four runs measured 240 samples and detected a 152-byte escaping allocation control
in a separate invocation of the same non-inlined helper. No cross-runtime speed claim
is made. Generation/scan/map-validation/index timings are separate in JSON; reuse does
not measure generation. 100M index payload is 134,217,728 bytes. Process working sets
were 3,368,857,600 managed and 3,345,006,592 AOT bytes. Payload excludes object headers
and native bookkeeping; working/private memory is process-wide and affected by mapping
residency. Raw native allocation totals are unmeasured. There was no RAM admission gate
or general memory cap. C: and E: free space was checked before the run.

## Negative checks and limitations

Five malformed CLI cases exited 1: missing directory argument, count below 65536,
zero iterations, unknown flag and nonexistent directory. A separately generated 65536
fixture was altered at event 100; `--reuse` rejected it at that exact event, exercising
the canonical oracle positive control. Truncating that file to one byte was rejected.
Each outcome is retained in JSON evidence. Production negative/property/mutation and
coverage results belong to the Data test qualification; the standalone probe itself
was not instrumented for coverage or mutation. These probe checks do not qualify
file-format interchange, GPU behavior, rendering or an interactive 120Hz target.

## Reproduction commands

After verifying the repository and artifact directories exist, set `$run` to a unique
existing run directory. `tools/DigitalDataProbe/README.md` includes directory checks.
The actual commands used were:

```powershell
dotnet build tools/DigitalDataProbe/DigitalDataProbe.csproj -c Release --artifacts-path "$run/build-managed"
dotnet "$run/build-managed/bin/DigitalDataProbe/release/DigitalDataProbe.dll" $run 1000000 240
dotnet "$run/build-managed/bin/DigitalDataProbe/release/DigitalDataProbe.dll" $run 100000000 240
dotnet publish tools/DigitalDataProbe/DigitalDataProbe.csproj -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json --artifacts-path "$run/build-aot"
& "$run/build-aot/publish/DigitalDataProbe/release_win-x64/DigitalDataProbe.exe" $run 1000000 240 --reuse
& "$run/build-aot/publish/DigitalDataProbe/release_win-x64/DigitalDataProbe.exe" $run 100000000 240 --reuse
dotnet restore tools/DigitalDataProbe/DigitalDataProbe.csproj --locked-mode
```

Managed build and native publish completed without warnings/errors; normal locked
restore passed afterward. AOT uses separate RID locks throughout referenced projects.
The BDN project built warning-free with the new 1M/10M benchmark entry.

## BenchmarkDotNet copied-source microbenchmarks

BenchmarkDotNet 0.15.8 executed all four jobs successfully in 159.69 seconds on the
Intel Core i5-10505 (12 logical / 6 physical cores). The CLI `--inProcess` added an
in-process default job alongside the class's ordinary out-of-process ShortRun job.
Results below retain these distinct configurations. Each operation queries 4096 bins
over a panning one-eighth extent. Copied-source setup is outside the measurement;
this is a different workload from mapped qualification and is not a speed comparison.

| Events | Job | Mean ms | 99.9% error ms | StdDev ms | BDN allocated/op |
|---|---|---:|---:|---:|---:|
| 1M | InProcessEmit default | 1.591 | 0.0310 | 0.0403 | 0 B |
| 1M | ShortRun | 1.641 | 0.4883 | 0.0268 | 0 B |
| 10M | InProcessEmit default | 4.157 | 0.0932 | 0.2629 | 34 B |
| 10M | ShortRun | 4.446 | 4.4225 | 0.2424 | 0 B |

The in-process 10M run reported 34 B/op; this remains unexplained and is not presented
as allocation-free. It does not negate the separate mapped non-inlined current-thread
measurements, which have a different scope. Shared-process interference is possible,
but no cause was established. ShortRun uses only three measured iterations and has
wide uncertainty. Eight high 10M in-process outliers were removed by BDN; raw logs and
CSV/HTML/Markdown reports remain in the bulk run directory. The Markdown summary is
also embedded in the bounded JSON evidence.

```powershell
dotnet build benchmarks/ViewportForge.Benchmarks/ViewportForge.Benchmarks.csproj -c Release --artifacts-path "$run/build-benchmark"
dotnet "$run/build-benchmark/bin/ViewportForge.Benchmarks/release/ViewportForge.Benchmarks.dll" --filter '*DigitalDataBenchmarks*' --inProcess --artifacts "$run/bdn"
```
