# Initial execution evidence — 2026-12-03

## Status and provenance

M0 first-pass research and M1 executable spikes exist. Neither milestone is fully
closed. Production M2–M7 have not started. Source implementation commit: **94c4af5**
(with 41ca5fa as the initial executable commit). Final Windows campaign:
`qualification-20261203T094618023`, completed 2026-12-03 09:47:14 UTC.

QualificationRunner recorded exact process arguments, expected/actual exits, elapsed
times and source hashes in its run-specific evidence.json. Inputs were unchanged
between its pre-build and post-run snapshots. `source-hashes.json` preserves those
byte hashes; `metrics.json` preserves the bounded summary. Git line-ending
normalization can change byte hashes across checkouts; distinguish it from semantic
source changes. Raw build, test, raster, presentation and timing logs remain under
CODEX_ARTIFACT_ROOT/ViewportForge/win-x64/<campaign>. Large run artifacts are not in Git.

Environment: Windows 11 10.0.26300.10075; Intel Core i5-10505, six physical/twelve
logical cores; Intel UHD Graphics 630, driver 31.0.101.2141; .NET SDK 10.0.404,
runtime 10.0.15. Graphics selection reported **D3D12 / IntegratedGPU**, not software.
WebGPUSharp 0.5.8 and its exact native hashes are in research/runtime-assets.json;
Avalonia Desktop 11.3.23, SkiaSharp 2.88.9, xUnit 2.9.3, CsCheck 5.0.1,
Coverlet collector 6.0.4, BenchmarkDotNet 0.15.8, Stryker.NET 5.2.0.

## Executed checks

- Windows solution build: pass, zero warnings/errors in the final campaign.
- xUnit: **16 passed, zero failed/skipped** on Windows, and **16 passed** on Ubuntu WSL.
- Two CsCheck campaigns: 10000 samples each, replay seed `1234567890123`;
  normalized workload bounds/indexing and randomized integer-width validation.
  No counterexample was found. This is not a parser or native-driver fuzz campaign.
- Independent CPU raster oracle: 129 rectangles at 1024×512. First stripe is full,
  next stripe contains eight pixels. This challenges partial ordering/index semantics.
- Physical GPU/reference: **524288 pixels passed**, BGRA channel tolerance 1/255,
  exact alpha/coverage. Test-only readback; normal rendering never reads framebuffer.
- Four CLI negative subprocess cases passed: unknown mode, malformed text, integer
  overflow, invalid dimension. Each returned expected exit 1; not counted as unit tests.
- Standalone Windows WebGPU: three-second presentation smoke exited zero.
- Avalonia Skia and WebGPU child: finite smoke exited zero, resize from requested
  1280×720 client to 1600×900 client at scale 1. The final GPU child recorded 89
  submitted frames and explicit stop before parent shutdown. Content height excludes
  the header. These are submission/lifecycle observations, not visual or latency proof.
- Final campaign: **14 process steps passed**, including build/test and the above modes.
- Native AOT: Windows x64 publication and direct execution passed physical GPU pixels
  and Avalonia GPU smoke. AOT desktop recorded 103 submitted frames and explicit stop.
- Linux x64 native AOT publication and direct execution passed CPU Skia and software
  Vulkan reference pixels, with the exact pinned SDK after the compatibility trial.
- StrictDoc **0.33.0** parsed/exported the real .sdoc tree after separator/field-order
  corrections; all 14 requirements remain Draft. Sphinx **9.2.0** built with `-W`.
  Source/XML documentation builds do not close production requirement acceptance.

The Windows UI automation runtime failed to start with CreateProcessWithLogonW 1920.
Desktop process/resize/submit checks ran through executable smoke mode; **no desktop
screenshot inspection or manual input/DPI-transition verification was completed**.
The offscreen differential raster results are actual pixel evidence, not screenshots.

## Coverage — report the denominator

Final Windows Coverlet CPU-suite scope: SurfaceProbe assembly, including generated
interop code: **7/213 lines (3.29%)**, **2/164 branches (1.22%)**. Workload and
SkiaWorkload are fully covered within their small source scope. GPU rendering, CLI,
Avalonia presentation, shutdown and native interop are not exercised by the unit-suite
coverage collector; their separately executed smoke/reference checks have no coverage
measurement. QualificationRunner and benchmark harness coverage was not measured.
No combined cross-platform coverage percentage or whole-framework full coverage claim.

## Mutation

Command: `dotnet stryker --config-file stryker-config.json --output <run>/mutation-final-solution`.
Stryker 5.2.0, two test sessions, Workload.cs only: **14 killed, zero survived,
zero timeouts, zero test errors; 100% of tested mutants**. 365 generated candidates:
22 compile errors, two block-filter exclusions and 327 mutate-filter exclusions;
351 skipped, 14 tested. This is not mutation evidence for shaders, ownership or UI.
No runaway intervention was needed. The workload source is unchanged by later
shutdown fixes. Explicit TargetFramework was needed because inherited-only TFM made
Buildalyzer select incompatible Visual Studio MSBuild. Once the solution existed,
explicit test-project configuration conflicted with solution context and was removed.

## Exploratory offscreen timing

Identical geometry: 16384 filled rectangles on a 128×128 normalized grid. GPU uses
one procedural instanced triangle draw; Skia loops equivalent rectangles. No dataset
fetch/upload, text, camera, LOD, hit-testing, streaming or contention workload exists.
There is no claim of an apples-to-apples production speedup from this microbenchmark.

Each row: 20 warmups then 120 timed frames; sorted-sample index ceil(p*(N-1)).
Shared workstation, uncontrolled OS background load. Values are wall-clock milliseconds.

| Path / resolution | p50 | p95 | p99 | Worst | Calling-thread managed B/frame |
|---|---:|---:|---:|---:|---:|
| Skia CPU, 1280×720 | 5.7105 | 7.1108 | 7.5586 | 7.7510 | 0.40 |
| Skia CPU, 3840×2160 | 13.2316 | 18.9122 | 25.4702 | 27.8825 | 0.40 |
| WebGPU D3D12, 1280×720 | 0.6748 | 0.7849 | 0.8260 | 0.8558 | 136.00 |
| WebGPU D3D12, 3840×2160 | 2.1497 | 9.2014 | 9.5344 | 10.1216 | 136.00 |

WebGPU timing includes CPU encode/submit **and queue completion wait**, not hardware
GPU timestamps or display/presentation. Allocation scope is the calling thread only;
background callback/finalizer/native/GPU allocations are unmeasured. The tiny Skia
0.40 value is observed harness-inclusive data, not rounded to a zero-allocation claim.
The WebGPU allocation target is not met. Its observed 4K p95 exceeds 8.33 ms even in
this simple workload. Earlier runs varied substantially; these results do not qualify
120 Hz or predict application latency. Individual frame arrays are not persisted by
the current probe; raw logs retain reported aggregates. Add raw trace export before
performance-regression qualification.

BenchmarkDotNet final ShortRun: one launch, three warmups/three measured iterations;
Skia 1280 width mean **4.963 ms**, standard deviation 0.6677 ms, 99.9% error half-width
12.182 ms; 3840 width mean **10.527 ms**, SD 0.5227 ms, error 9.537 ms. MemoryDiagnoser
reported no managed allocation (`-`) in this CPU benchmark's scope. Very wide intervals
make this a baseline exercise, not a statistically strong performance claim. The
workload/Skia sources were unchanged by later provenance and window-shutdown fixes.
Raw results are under the initial run's benchmarkdotnet-final/results directory.

Unmeasured: hardware GPU time, input-to-display latency, presentation percentiles,
native allocations, GPU memory, process peak memory, upload/copy counters, preparation,
initialization and resize latency. The one explicit draw and lack of engineering data
uploads are source observations, not profiler measurements. No 8K or 100M dataset run.

## Linux qualification and native packaging

Ubuntu 24.04 on WSL2 kernel 6.18.58.1, Linux x64. Initial compatibility trial used
installed SDK 10.0.402/runtime 10.0.13 with an explicit isolated global.json override.
CPU tests passed, but its AOT restore emitted NU1903 for compiler 10.0.13. The
[upstream advisory](https://github.com/advisories/GHSA-p3jp-9v83-76w9) identifies versions
before 10.0.14 as affected. That build is historical, not a release baseline.

Installed SDK **10.0.404** into an isolated native-WSL artifact directory, restored
the checkout's actual global.json, then reran the 16 tests, software reference and
AOT publish/execution successfully. No NU1903 warning appeared in that pinned publish.
Compiler: Ubuntu clang 18.1.3. The system SDK and installed libraries were preserved.

Dawn initially failed loading: libc++.so.1, libc++abi.so.1, libunwind.so.1 missing.
Downloaded/extracted distro libc++1-18, libc++abi1-18 and libunwind-18, all
1:18.1.3-1ubuntu1, to isolated native storage; LD_LIBRARY_PATH supplied them only to
the experiment. Native image selection: **llvmpipe LLVM 20.1.2, Mesa 25.2.8,
Vulkan, AdapterType.CPU**. 524288 pixels passed under JIT and pinned AOT.
Physical-only gpu-check correctly rejects this adapter. WSL /dev/dxg presence did
not establish a physical Vulkan adapter. Loader emitted dynamic-buffer-limit reduction
warnings; no physical Linux GPU or Linux presentation was qualified.

An exploratory pre-pinned software Vulkan 720p run: p50 6.3791 ms, p95 7.6967,
p99 8.0520, worst 8.0750, 136 calling-thread B/frame. Pinned Linux AOT Skia 30-frame
smoke: p50 2.9523 ms, p95 4.1272, p99/worst 4.2164; zero calling-thread bytes reported.
Do not compare these different runtime/configuration/sample scopes as speedup evidence.

AOT publication changes conditional package references. Separate platform lockfiles
under SurfaceProbe/locks preserve AOT compiler/native content hashes without rewriting
the normal packages.lock.json. Canonical restore required --force-evaluate after the
initial publish; ordinary locked restore is checked again after separated publication.
Bundled native RIDs are packaging contents, not platform qualification. macOS/ARM64,
Linux desktop, redistribution notices/SBOM and minimum OS dependencies remain open.

## Repository and continuation

Local branch feasibility/m0-m1; no remote, push, PR or CI dispatch. CPU and manual
self-hosted physical-GPU workflows are definitions only. No generated binaries, raw
reports, machine paths or third-party artwork are committed. Documentation tooling measured
318465298 bytes of ignored NTFS workspace storage before subsequent execution after the exFAT install was stopped;
large reports/cache and Windows AOT outputs stay on E:, Linux builds on native WSL.

Next gates: raw deterministic ownership and failure cleanup; negotiated surface
capabilities; imported-image/semaphore composition with adapter identity; persistent
uploaded irregular engineering data; Linux presentation and DPI/input. See roadmap.md
for milestone estimates and the source-backed matrix for conditional technology choices.