# M4 binary32 compute evidence (2026-12-05)

Implemented standalone `ComputeReducer` plus scalar/SIMD binary32 references and WGSL.
The physical adapter was Intel(R) UHD Graphics 630, D3D12, driver 31.0.101.2141.
SDK 10.0.404; runtime .NET 10.0.15; WebGPUSharp 0.5.8; Windows10.0.26300.
Source hashes and mutation embedded-source hash are in verification-source-hashes.json.

Executed from repository root:

- `dotnet build experiments/ReductionProbe -c Release`: pass, zero warnings/errors.
- `dotnet restore experiments/ReductionProbe --locked-mode`: pass.
- `dotnet restore tests/ViewportForge.ReductionTests --locked-mode`: pass.
- CPU `dotnet test tests/ViewportForge.ReductionTests -c Release --collect:'XPlat Code Coverage' --results-directory <run>/final-cpu-tests`: 4 passed, 2 native skipped, zero failures.
- Same test command with VIEWPORTFORGE_NATIVE_GPU_TESTS=1 and frozen-native-tests output: 6 passed, zero skipped/failures. Includes terminal failure before encoding, after submission and before mapping; application reference/userdata counters return to zero. Invalid upload preserves resident data.
- `dotnet run --project experiments/ReductionProbe -c Release -- --check --benchmark` with native opt-in: 86 scalar/SIMD/GPU fixtures, 10000 partition properties, 4 negative cases passed; fixed CLI seed0x4A10. xUnit CsCheck seeds564612051130/564612051131; 1000 partition and200 independent scan cases.
- From experiments/ReductionProbe, `dotnet stryker --config-file stryker-config.json --output <run>/final-mutation`, native opt-in disabled, pinned SDK MSBuild.dll: 57 killed,5 survived,0 timeouts/errors,62 tested,91.94%.9 compile errors and450 ignored by configured scope/filter. Boundary visibility/comment was narrowed afterward without changing runtime behavior; exact mutation source is embedded in report and hashed separately.

Coverage scope/results are in coverage-results.json: CPU reducer100% line/branch;
compute96.55% line/64.28% branch; linked completion80.48%/34.61%; Program unmeasured by
xUnit(0%). Aggregate includes all these classes, so do not compare it to CPU-only coverage.
WGSL line/branch coverage, raw driver allocations and actual driver-induced timeout/loss
remain unmeasured. Native fault checks are finite injected scenarios, not native-driver
fault guarantees. GPU native code is not mutation-tested per mutant.

Five surviving CPU mutants remove the exception message, remove redundant checked
conversion under the validated bounded contract, choose always-scalar/always-SIMD, or
route an exactly full vector to the scalar tail. No unresolved numerical failure was
observed. These equivalent-output survivors do not qualify implementation performance.

The initial native fixture exposed subnormal flushing in GPU floating min/max. The final
shader reduces monotonic IEEE binary32 integer keys, preserving exact finite f32 extrema
and canonical positive zero, and classifies NaN bits explicitly. This does not qualify
GPU floating arithmetic, double-precision reduction or double-to-float data conversion.

benchmark-results.json contains the final 30-warm/240-measurement results for100k/1M/10M
inputs and4096 bins, including percentiles, initialization, upload bytes and allocations.
Full-upload GPU p50 was0.7048/3.2022/41.2948ms; CPU SIMD0.3539/2.2023/15.1447ms. Resident
GPU p50 was0.5263/0.6370/5.6239ms. All measured current-thread allocation counters were0.
Full upload was slower than SIMD in these runs. Ambient workstation contention was not
controlled; worst-case tails are retained. Results measure completed queue plus compact
result mapping/copy, not GPU timestamps, monitor presentation or input latency. No
framebuffer readback, physical Linux/macOS,120Hz or AOT qualification is claimed.

Bulk logs, coverage and mutation reports remain under the unique checked E: directory
recorded in verification-source-hashes.json. No commit, push or CI dispatch was performed.
