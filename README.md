# ViewportForge

[![CPU tests and docs](https://github.com/jeffadickson/ViewportForge/actions/workflows/cpu-verification.yml/badge.svg)](https://github.com/jeffadickson/ViewportForge/actions/workflows/cpu-verification.yml)

GPU-native engineering visualization for modern .NET — **bounded M5 digital waveform integration**.
Public Core, Rendering, WebGPU, Reference and Skia libraries provide bounded primitive
rendering. Interaction, Text, Avalonia and optional Automation add typed viewport commands,
numeric axes, cached shaped text/GPU glyph instancing, a Windows GPU presentation host,
Skia fallback and bounded MCP stdio. Data and Waveforms add exact multiresolution
analog sources, mapped files, bounded streaming and a native waveform viewer.
The mapped data path has executed a 100-million-sample independent-oracle check.
Digital sources now add exact integer ticks, four-state buses, transition summaries
and a native timing viewer. A separate 100-million-transition mapped oracle passed;
see [M5 data results](docs/verification/m5-large-data-results.md) and the
[digital sample](samples/DigitalTimingViewer/README.md).
See [M5 acceptance and limitations](docs/verification/m5-results.md) and
[reproduction](docs/verification/m5-reproduction.md).
120 Hz and input-to-display latency are unqualified; see the M4 results for measured limits.
MIT licensed; dependency licenses and native notices remain separate obligations.

Text performance is now locally characterized on Intel UHD630 through actual Skia
CPU/GPU and WebGPU paths. See [text qualification](docs/performance/text-qualification.md)
for distributions, native Skia batching reference, preparation/allocation costs and
the distinction between completed rendering and display qualification.

The architecture keeps engineering storage, visibility/LOD, double/integer coordinate
transforms, rendering batches, GPU resources, host surfaces, interaction and text
separate. Avalonia remains an adapter; Core has no UI/backend dependency.

- [Research survey and source evidence](docs/research/survey.md)
- [Weighted technology matrix](docs/research/decision-matrix.md)
- [Recommended architecture](docs/architecture/recommended-architecture.md) and [initial design](docs/architecture/initial-design.md)
- [Requirements traceability](docs/requirements/traceability.md)
- [Verification results and limitations](docs/verification/initial-results.md)
- [Five simulated reviews](docs/verification/review-dispositions.md)
- [Priorities and effort by milestone](docs/architecture/roadmap.md)
- [M2 acceptance and measurements](docs/verification/m2-results.md), [API conventions](docs/architecture/m2-foundation.md) and [reproduction](docs/verification/m2-reproduction.md)
- [M3 glyph-cache continuation](docs/verification/m3-glyph-results.md) and [ADR0009](docs/decisions/0009-bounded-glyph-cache.md)
- [M3 slice status](docs/verification/m3-slice-results.md), [reproduction](docs/verification/m3-slice-reproduction.md) and [text reuse research](docs/research/m3-text.md)
- [M4 results](docs/verification/m4-results.md), [reproduction](docs/verification/m4-reproduction.md), [analog architecture decision](docs/decisions/0011-m4-analog-data.md) and [waveform sample](samples/WaveformViewer/README.md)

## Analog waveform viewer

```powershell
if (-not (Test-Path -LiteralPath 'samples/WaveformViewer' -PathType Container)) { throw 'Use checkout root' }
dotnet run --project samples/WaveformViewer -c Release
# Windows physical WebGPU surface; use --stream for acknowledged block acquisition:
dotnet run --project samples/WaveformViewer -c Release -- --gpu --stream --samples 1000000
```

The sample uses the reusable Data/Waveforms libraries and existing text/viewport adapters.
Unknown samples break detailed traces and appear as amber overview markers. Wheel zoom
is cursor-centered in time; middle/right drag pans time and voltage. Shift+drag selects
a measurement interval; Ctrl+Shift+drag box-zooms both axes; R fits/resumes streaming
follow and Ctrl+Z/Y traverses history. Mapped input requires an explicitly understood
uniform interval/origin because its raw values file contains no timing metadata.
See the sample README for format, MCP, smoke and mapped-file commands.

## Interactive engineering viewport

`ViewportForge.Interaction` handles typed pan, cursor-centered zoom, selection and
bounded undo/redo over double-world rectangles. `ViewportForge.Avalonia` translates
native input and retains immutable geometry in three fixed buffers. The working host
uses a directly leased Skia canvas, with Windows native-child WebGPU presentation
available through `--gpu`. See the M3 completion report for its qualified boundary.

```powershell
if (-not (Test-Path -LiteralPath 'samples/InteractiveGallery' -PathType Container)) { throw 'Use checkout root' }
dotnet run --project samples/InteractiveGallery -c Release
# Automated typed-operation/resize smoke, then close:
dotnet run --project samples/InteractiveGallery -c Release -- --smoke
```

Middle/right drag pans, wheel zooms, left click selects, R resets, and Ctrl+Z/Y
undo/redo. A bounded append-only glyph cache now renders an embedded OFL Noto Sans engineering
annotation. Warm preparations reuse masks; white text uses integer physical pixels.
TextProbe separately validates reuse of Avalonia's existing shaping and
font fallback. It is not a production glyph atlas or independent Unicode conformance
suite. See the results for missing glyphs and platform qualification limits.

## Public rendering foundation

`src` contains the reusable libraries. `samples/PrimitiveGallery` exercises their shared
typed rendering command without depending on experiments or Avalonia. Rectangles,
circles and thick round-capped segments use contiguous 64-byte instance records;
WebGPU submits one instanced triangle draw. Three bounded upload regions are retired
by queue completion. Reference is the analytic pixel oracle; Skia is a native CPU baseline.

```powershell
if (-not (Test-Path -LiteralPath 'samples/PrimitiveGallery' -PathType Container)) { throw 'Use checkout root' }
dotnet run --project samples/PrimitiveGallery -c Release -- webgpu 1280 720 4096 120 --hardware
dotnet run --project samples/PrimitiveGallery -c Release -- reference 320 180 256 30
dotnet run --project samples/PrimitiveGallery -c Release -- skia 320 180 256 30
```

These print CPU raster or encode/submit/queue-completion percentiles, not presentation
latency. `--export=existing-directory/image.png` explicitly reads back for inspection;
normal GPU frames do not. `--clipped` exercises large geometry with small visible clips.
World coordinates are doubles. Primitive inputs are already rebased physical pixels,
bounded to magnitude 8192; adapters must clip larger world geometry before float conversion.
The APIs are a foundation, not a claim of final release/platform qualification.

## Historical feasibility experiments

`experiments/SurfaceProbe` implements equivalent procedural filled rectangles through
Skia CPU raster, native WebGPU offscreen, standalone Windows WebGPU presentation,
Avalonia custom Skia drawing, and an Avalonia-hosted Windows WebGPU child window.
The GPU uses one instanced triangle draw, not one call per primitive. This procedural
workload omits dataset transfers and is not representative large-data qualification.

WebGPUSharp 0.5.8 supplies the trial Dawn runtime. Its managed wrapper API relies on
finalization and fails the production lifetime requirement. It remains a spike;
a separate raw-handle offscreen trial now exercises explicit release and callback
lifetime. Presentation ownership and compositor integration still gate the later host
contracts; ADR0007 establishes the separate offscreen M2 contract.
Normal rendering has no framebuffer readback. The `gpu-check`/`gpu-reference` modes
read back only for independent reference verification.

## Build, test and local demonstration

Install the SDK identified by global.json (.NET 10.0.405). Native AOT requires the
platform's native compiler/linker toolchain. AOT lockfiles live separately under
SurfaceProbe/locks so publishing cannot rewrite the normal restore lock. NuGet versions and transitive content
hashes are locked. Run these PowerShell commands from the checkout root:

```powershell
$repo = (Get-Location).Path
if (-not (Test-Path -LiteralPath (Join-Path $repo 'ViewportForge.slnx') -PathType Leaf)) { throw 'Use the repository root' }
dotnet restore ViewportForge.slnx --locked-mode
dotnet build ViewportForge.slnx -c Release --no-restore
dotnet test tests/ViewportForge.ExperimentTests -c Release --no-build
# Creates a unique artifact run; CPU tests, coverage, negative CLI cases and timings:
dotnet run --project tools/QualificationRunner -c Release --
# Windows physical-GPU differential check plus finite presentation/resize smoke runs:
dotnet run --project tools/QualificationRunner -c Release -- --gpu --desktop
# Interactive windows (close normally; mouse wheel changes Skia visible count):
dotnet run --project experiments/SurfaceProbe -c Release -- avalonia-skia
dotnet run --project experiments/SurfaceProbe -c Release -- avalonia-gpu
```

QualificationRunner uses CODEX_ARTIFACT_ROOT, otherwise E:\Artifacts on Windows and
a native temporary directory on Linux. It checks the parent directory, emits exact
commands/results and source hashes, and writes bulk builds/coverage/logs there.
Its five-minute process deadline is a runaway guard, not a performance target.

CLI: `SurfaceProbe <mode> [width height count frames]`. Defaults: 1280×720,
16384 rectangles, 120 measured frames after 20 warmups. Limits: dimensions/count
1..16384; frames 1..100000. Native standalone interprets the final argument as
**duration in seconds**. Avalonia ignores that final argument; `--smoke` closes after
three timer ticks and changes window size once. Child height excludes the text header.
GPU surface creation currently supports HWND only. Pan/zoom and GPU input are not
implemented. Native-child overlays and complex clipping remain unqualified.

`gpu-check` requires a physical integrated/discrete adapter and checks 524288 pixels
against an independent partial-grid oracle. `gpu-reference` runs the same test with
any adapter, including software; its success is not physical-GPU qualification.
`gpu` reports adapter/backend/type and completion timings; it may choose software.
`skia` is explicitly CPU raster. Color tolerance is one BGRA quantization unit with
exact alpha and coverage in a linear BGRA8Unorm target.

## Benchmarks, mutation and documentation

```powershell
$repo = (Get-Location).Path
if (-not (Test-Path -LiteralPath (Join-Path $repo 'ViewportForge.slnx') -PathType Leaf)) { throw 'Use the repository root' }
$artifactRoot = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (-not (Test-Path -LiteralPath (Split-Path -Parent $artifactRoot) -PathType Container)) { throw 'Artifact parent is missing' }
if (-not (Test-Path -LiteralPath $artifactRoot -PathType Container)) { New-Item -ItemType Directory -Path $artifactRoot | Out-Null }
$run = Join-Path $artifactRoot ('ViewportForge/manual-' + (Get-Date -Format yyyyMMdd-HHmmss))
if (-not (Test-Path -LiteralPath $run -PathType Container)) { New-Item -ItemType Directory -Path $run | Out-Null }
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release --artifacts-path (Join-Path $run 'bdn-host') -- --filter '*Raster*' --job short --artifacts (Join-Path $run 'benchmarkdotnet')
dotnet tool restore
dotnet stryker --config-file stryker-config.json --output (Join-Path $run 'mutation')
dotnet publish experiments/SurfaceProbe -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -p:RestoreLockedMode=true --artifacts-path (Join-Path $run 'aot-build') -o (Join-Path $run 'aot-publish')
& (Join-Path $run 'aot-publish/SurfaceProbe.exe') gpu-check
```

Stryker mutates Workload.cs and NativeCompletion.cs; native GPU tests remain opt-in. Explicit TargetFramework in each project is needed
for this Stryker/Buildalyzer version on this machine; inheriting it only from props
selected an incompatible Visual Studio MSBuild. Mutation results are scoped to the selected methods; the current callback campaign
has survivors and uncovered native branches. See raw ownership evidence for counts.

For docs, use a disposable NTFS tooling environment on Windows: the initial exFAT
installation was too slow. Keep large reports/cache on the artifact drive. Python is
used only for required StrictDoc/Sphinx tooling. Create a checked `artifacts` directory,
create its docs-venv with `python -m venv`, install docs/requirements/tooling.txt and
docs/sphinx/tooling.txt with pip `--no-compile`, then run:

```text
strictdoc export docs/requirements --formats html --output-dir <checked-artifact-run>/strictdoc
sphinx-build -W -b html docs/sphinx <checked-artifact-run>/sphinx
```

All StrictDoc requirements remain Draft; the trace table distinguishes observations
from production acceptance. XML docs are generated for the public experiment APIs.

## Linux qualification

The following baseline used an earlier SDK and matching lockfiles. The initial WSL environment had 10.0.402; a compatibility snapshot used that SDK.
An isolated installation of 10.0.404 was then used for the exact pinned baseline;
see verification for the actual outcomes. The system SDK was preserved.
Dawn's Linux binary needs libc++.so.1, libc++abi.so.1 and libunwind.so.1. On Ubuntu
24.04 these were supplied in an isolated directory from libc++1-18, libc++abi1-18
and libunwind-18 packages. Set LD_LIBRARY_PATH to that checked extracted lib directory
before `dotnet run --project experiments/SurfaceProbe -c Release -- gpu-reference`.
A normal managed workstation may instead install its distro's matching runtime
packages through its administrator. The WSL adapter selected llvmpipe CPU/Vulkan;
physical-GPU qualification correctly rejects it. Linux x64 X11/XWayland presentation
is now exercised in all three experiments; native Wayland remains open.

## CI and project status

Pushes and pull requests run locked Release builds and CPU tests on Windows and Linux. Another job builds Sphinx and exports StrictDoc. Physical GPU qualification requires a separate manual run on a compatible workstation.

M0 is an initial survey with explicit deeper source-audit gaps. M1 has executable
Windows hardware and Linux software experiments, explicit raw presentation ownership,
input/resize/suspend checks and startup DPI scaling trials. External texture import,
live monitor transitions, multi-window/device loss and the broader hardware matrix
remain open. Production milestones M2–M7 have not started.
## M1 raw-handle continuation

[Raw ownership evidence](docs/verification/raw-ownership-results.md) records the
separate offscreen raw FFI path as historical evidence. The desktop WebGPU demos now
use raw handles; the managed `gpu` CLI remains the historical wrapper baseline.

New modes: `raw-gpu` measures encode/submit/completion; `raw-check` requires physical
hardware and verifies first, partial and final grid rows; `raw-reference` permits any
adapter and reports its actual type; `raw-lifecycle` runs bounded repeated lifecycles,
abandoned native results, pending shutdown and malformed-shader checks. Its final
argument is cycle count (default 8, maximum 64). Reference modes use fixed 1024×512
oracle dimensions and counts 1, 129, 16384. No production precision/AA equivalence is claimed.

CPU tests run by default with native tests explicitly skipped. To execute native tests
and collect their separate coverage on a Windows GPU workstation:

```powershell
$repo = (Get-Location).Path
if (-not (Test-Path -LiteralPath (Join-Path $repo 'ViewportForge.slnx') -PathType Leaf)) { throw 'Use the repository root' }
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '1'
$env:VIEWPORTFORGE_ALLOW_SOFTWARE_GPU = '0'
try { dotnet test tests/ViewportForge.ExperimentTests -c Release --collect:'XPlat Code Coverage' }
finally { Remove-Item Env:VIEWPORTFORGE_NATIVE_GPU_TESTS; Remove-Item Env:VIEWPORTFORGE_ALLOW_SOFTWARE_GPU }
```

Linux software verification must explicitly set both VIEWPORTFORGE_NATIVE_GPU_TESTS=1
and VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=1. It is native-backend correctness verification,
not physical-GPU qualification. Physical-only modes reject a CPU adapter.

Physical-GPU BenchmarkDotNet: use the checked artifact `$run` from the earlier block,
`--artifacts-path (Join-Path $run 'bdn-host')`, filter `'*RawGpuBenchmarks*'`, job short,
and `--artifacts (Join-Path $run 'benchmarkdotnet-raw')`. Redirecting only reports does
not shorten generated native DLL paths; the host build path must also be redirected.
The first long-path attempt produced no measurements and is recorded as failed.

## M1 presentation and uploaded-data trials

See [M1 evidence and remaining qualification](docs/verification/m1-results.md) and
[composition investigation](docs/research/m1-composition.md). Add `--uploaded` after
all numeric arguments to use equivalent cached irregular rectangles in raw GPU,
native, Avalonia and Skia paths. The GPU uploads one 262144-byte instance buffer;
framebuffer readback is restricted to reference tests.

```powershell
if (-not (Test-Path -LiteralPath (Join-Path (Get-Location) 'experiments/SurfaceProbe') -PathType Container)) { throw 'Use repository root' }
dotnet run --project experiments/SurfaceProbe -c Release -- avalonia-gpu 1280 720 16384 120 --smoke --uploaded
dotnet run --project experiments/SurfaceProbe -c Release -- avalonia-skia 1280 720 16384 120 --smoke --uploaded
dotnet run --project experiments/SurfaceProbe -c Release -- native 1280 720 16384 3 --smoke --uploaded
```

Omit `--smoke` for interactive use (native's final number remains its duration).
Wheel changes visible count through the shared typed trial command. Smoke asserts
positive frame submission, resize, command effect, canceled close, minimize/resume
and raw cleanup. Skia injects its shared command adapter; native paths inject actual
OS messages/events. Hardware input latency is not measured.

On Linux use an accessible X11 server (`DISPLAY`) and `libX11.so.6`. XWayland is
supported through X11; a native Wayland surface is not implemented. The child uses
the default screen's visual; multi-screen and arbitrary visual selection are open.
For startup scaling checks, use both `AVALONIA_SCREEN_SCALE_FACTORS=1` and
`AVALONIA_GLOBAL_SCALE_FACTOR=1.5` (or `2`) with the Avalonia commands above.
These are real Avalonia platform scaling overrides, not live OS monitor transitions.

The actual Windows compositor advertises D3D11 shared image handles with keyed mutex
and no semaphore types. Pinned Avalonia's imported image consumer copies to a GPU
snapshot texture. The pinned WebGPU binding lacks the required Dawn producer bridge.
No external-image import, adapter match, zero-copy path or production backend selection
is claimed from the capability query.

## Composition and engineering decision demo

The focused experiment now renders actual WebGPU into an Avalonia imported texture on
Windows with matched adapter identity and keyed-mutex synchronization. It uses the exact
pinned Dawn header/runtime, with a GPU snapshot copy and no normal CPU framebuffer readback.
The additional waveform slice uses an independent exact min/max/unknown hierarchy,
double camera, pan/zoom, an inspection cursor and a pinned reference/delta-time readout.

```powershell
if (-not (Test-Path -LiteralPath (Join-Path (Get-Location) 'experiments/SurfaceProbe') -PathType Container)) { throw 'Use checkout root' }
dotnet run --project experiments/CompositionProbe -c Release -- --webgpu --smoke
dotnet run --project experiments/SurfaceProbe -c Release -- waveform-gpu 1280 720 1000000 --smoke
dotnet run --project experiments/SurfaceProbe -c Release -- waveform-skia 1280 720 1000000 --smoke
```

Omit `--smoke` for interactive windows. Drag to pan; wheel zooms around the inspection
cursor; use **Set reference at cursor** to pin the thick marker and read delta_t. The
interactive trial is bounded to1,000–10,000,000 samples. These are M2/M3 decision slices,
not completed production milestones. Windows composition is experimental; Linux retains
X11/native-child and Skia paths. No zero-copy,120Hz or input-latency qualification is claimed.

[Decision evidence](docs/verification/decision-results.md),
[reproduction](docs/verification/decision-reproduction.md), and
[architecture direction](docs/decisions/0005-composition-and-engineering-direction.md)
record measurements, coverage, mutation limits and remaining gates.

The next experimental M2 step separates cursor overlays from waveform reduction,
coalesces camera preparation at frame boundaries, and retains immutable geometry in
three bounded CPU slots. See [frame preparation evidence](docs/verification/frame-preparation-results.md)
and [ADR-0006](docs/decisions/0006-bounded-waveform-publication.md). This does not close M2/M3.

## M3 integrated interactive viewport

The bounded M3 gallery now combines typed pan/zoom/selection/snapping, numeric engineering
axes, shaped cached text, ordered GPU glyph batches and optional MCP automation. See
[completion evidence and limits](docs/verification/m3-completion-results.md) and
[ADR0010](docs/decisions/0010-m3-gpu-text-and-automation.md). Earlier partial M3 statements
above describe historical slices. Broad hardware/performance/release qualification remains M7.

```powershell
if (-not (Test-Path -LiteralPath (Join-Path (Get-Location) 'samples/InteractiveGallery') -PathType Container)) { throw 'Use repository root' }
dotnet restore ViewportForge.slnx --locked-mode
dotnet run --project samples/InteractiveGallery -c Release -- --gpu
# Skia fallback, including Linux: omit --gpu.
# Add --smoke to exercise commands, resize, queue/draw progress and cleanup.
```

Windows --gpu uses an HWND child and GPU blit to the negotiated surface. It does not
claim zero-copy, arbitrary Avalonia overlays or input-to-display timing. Shift-drag box
selects, Ctrl+Shift-drag box zooms, Ctrl-click toggles, Alt-motion snaps; arrows pan,
plus/minus zoom, Esc hides the cursor. Text positions use integer physical pixels.
At most4096scene rectangles,32768prepared primitives,4096glyphs/frame and256atlas cells
are supported by this gallery. Capacity/missing-glyph failures are explicit.

MCP stdio uses the same13typed commands and validation, with the official SDK and a
bounded transport. Launch the built gallery with --mcp (optionally --gpu); stdout is
reserved for protocol messages and diagnostics use stderr. The reproducible SDK-client
probe drives the actual desktop process, not a duplicate test model:

```powershell
if (-not (Test-Path -LiteralPath (Join-Path (Get-Location) 'tools/GalleryAutomationProbe') -PathType Container)) { throw 'Use repository root' }
dotnet build ViewportForge.slnx -c Release --no-restore
dotnet run --project tools/GalleryAutomationProbe -c Release --no-build -- samples/InteractiveGallery/bin/Release/net10.0/InteractiveGallery.dll --gpu
```

For physical GPU timing set VIEWPORTFORGE_NATIVE_GPU_TESTS=1 and run the benchmark entry
point with --gpu-text-probe. It reports p50/p95/p99/worst **host encode/submit plus queue
completion**, draw/upload/resource counters and current-thread allocations. It excludes
shaping, readback and display. Tail timing has not qualified120Hz; no isolated GPU time
or input latency is inferred. Keep long benchmark reports under a checked unique
CODEX_ARTIFACT_ROOT/E: directory as in the commands above. CPU CI now includes the
Automation tests; workflow definitions were updated without dispatching a remote run.

Desktop smoke uses a normally shown GUI window. Forcing SW_HIDE can suppress frame
progress and is not presentation qualification. The current completed acceptance is
269Windows tests /266Linux tests plus3explicitWindows-only skips; NativeAOT gallery
execution passed on both. See the completion report for coverage, mutation gaps,
failed attempts and measured tails;120Hz/20msdisplay latency remain unqualified.
