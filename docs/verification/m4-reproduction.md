# M4 reproduction

Run from the existing checkout. Windows qualification uses .NET10.0.404 and its pinned
locks; GPU/desktop flags are explicit. No workflow dispatch is needed or authorized.

```powershell
if (-not (Test-Path -LiteralPath 'src/ViewportForge.Data' -PathType Container)) { throw 'Use checkout root' }
$artifactRoot = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (-not (Test-Path -LiteralPath $artifactRoot -PathType Container)) { throw 'Artifact root missing' }
$run = Join-Path $artifactRoot ('ViewportForge\m4-replay-' + (Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Path $run -ErrorAction Stop | Out-Null
dotnet restore ViewportForge.slnx --locked-mode --artifacts-path (Join-Path $run 'build')
dotnet build ViewportForge.slnx -c Release --no-restore --artifacts-path (Join-Path $run 'build')
# Normal CPU correctness: native GPU/desktop checks remain explicitly skipped.
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '0'
$env:VIEWPORTFORGE_DESKTOP_TESTS = '0'
dotnet test ViewportForge.slnx -c Release --artifacts-path (Join-Path $run 'build') --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'coverage') -p:RestoreLockedMode=true
# Complete runner: real Windows GPU and visible desktop required. --large generates
# an 800MB100M-sample fixture; every measured CPU query compares independent evidence.
dotnet run --project tools/QualificationRunner -c Release -- --m4 --gpu --desktop --large
```

The runner creates its own unique artifact directory under CODEX_ARTIFACT_ROOT/default
E:. It captures source hashes before build and checks unchanged inputs afterward.
Its GPU timing is completed offscreen work; desktop counters are not monitor timestamps.
The source/data oracle is not a claim of arbitrary simulation-format support.

For the actual waveform command/geometry/completed-rendering timing path:

```powershell
if (-not (Test-Path -LiteralPath 'benchmarks/ViewportForge.Benchmarks' -PathType Container)) { throw 'Use checkout root' }
$dataRun = Join-Path $run 'analog-data'
if (-not (Test-Path -LiteralPath $run -PathType Container)) { throw 'Run the setup block first' }
if (-not (Test-Path -LiteralPath $dataRun -PathType Container)) { New-Item -ItemType Directory -Path $dataRun | Out-Null }
dotnet (Join-Path $run 'build/bin/AnalogDataProbe/release/AnalogDataProbe.dll') $dataRun 100000000 1000
$rawFile = Join-Path $dataRun 'analog-v1-100000000.f64'
if (-not (Test-Path -LiteralPath $rawFile -PathType Leaf)) { throw 'Data qualification did not produce its fixture' }
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '1'
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release -- --analog-viewport-probe $rawFile
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release -- --filter '*Analog*' --artifacts (Join-Path $run 'bdn')
```

The first probe alternates a one-physical-pixel pan through the real controller,
copies a complete batch and optionally submits/waits on WebGPU. It covers1280/3840
width, overview/detail,30warm/240measured. Excludes labels, UI layout and display.
The BDN full reductions and indexed queries are different work; compare only equivalent
scalar/SIMD operations. See ReductionProbe README for float32 GPU compute and native opt-in.

Native AOT must use separate per-project RID locks, including every referenced project:

```powershell
if (-not (Test-Path -LiteralPath samples/WaveformViewer -PathType Container)) { throw 'Use checkout root' }
dotnet publish samples/WaveformViewer -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -p:RestoreLockedMode=true -o (Join-Path $run 'viewer-aot')
& (Join-Path $run 'viewer-aot/WaveformViewer.exe') --gpu --stream --smoke
dotnet restore ViewportForge.slnx --locked-mode
```

Mutation configuration files live at the repository root; run each from its target src
project. Resolve MSBUILD_EXE_PATH to the pinned SDK MSBuild.dll when Buildalyzer chooses
an older Visual Studio. Use two workers and separate artifact/bin/obj directories, and
rebuild normal outputs afterward. Retain timeouts, compile errors, survivors and source
hashes; a score is not proof. StrictDoc/Sphinx use docs/tooling-lock.txt and their real
export/build commands. See the M4 evidence manifest for exact executed scopes/outcomes.

The local tool manifest pins ReportGenerator5.6.3 alongside Stryker. After `dotnet tool
restore`, `dotnet reportgenerator "-reports:<run>/coverage/**/coverage.cobertura.xml"
"-targetdir:<run>/coverage-summary" -reporttypes:JsonSummary` produces a measured
summary. Replace placeholders with existing checked paths. Ordinary restore works;
do not add `--allow-roll-forward` to installation because it conflicts with this
package's legacy runtime configuration. Keep Windows/Linux scopes separate and record
whether multiple coverage inputs were unioned per module. Linux source links require
Linux-accessible paths even when XML summary metrics are read on Windows.

Linux: use a native Linux checkout/build tree and the same normal locked restore/tests.
Skia desktop requires X11/Wayland available to Avalonia. Windows native-child `--gpu`
is intentionally unsupported elsewhere; CPU tests must not pretend to qualify it.
The initial WSL service failure cleared during M4. Fresh Linux execution uses the
pinned SDK in an isolated native directory and the previously extracted distro
libc++/libc++abi/libunwind runtimes via a process-local LD_LIBRARY_PATH. See final
evidence for software-Vulkan versus physical-GPU scope; M3 results are historical.
