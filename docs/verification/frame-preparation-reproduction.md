# Reproduce bounded frame preparation

Use the pinned SDK and an existing checkout. These commands run locally and do not
push or dispatch CI. Artifacts need a unique writable directory on the configured
artifact drive. A physical GPU and desktop checks require explicit opt-in.

```powershell
$repo = (Get-Location).Path
if (-not (Test-Path -LiteralPath (Join-Path $repo 'experiments/SurfaceProbe') -PathType Container)) { throw 'Use checkout root' }
$root = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (-not (Test-Path -LiteralPath $root -PathType Container)) { throw 'Artifact root unavailable' }
$run = Join-Path $root ('ViewportForge-frame-' + (Get-Date -Format yyyyMMdd-HHmmss))
if (Test-Path -LiteralPath $run) { throw 'Run directory already exists' }
New-Item -ItemType Directory -Path $run | Out-Null
Get-PSDrive C,E | Select-Object Name,Free
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test tests/ViewportForge.ExperimentTests -c Release --no-build --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'cpu-coverage')
dotnet test tests/ViewportForge.EngineeringTests -c Release --no-build

# Optional physical Windows GPU + HWND scope. Software adapters are rejected.
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '1'
$env:VIEWPORTFORGE_ALLOW_SOFTWARE_GPU = '0'
$env:VIEWPORTFORGE_DESKTOP_TESTS = '1'
dotnet test tests/ViewportForge.ExperimentTests -c Release --no-build --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'physical-coverage')
dotnet run --project experiments/SurfaceProbe -c Release --no-build -- waveform-skia 1280 720 1000000 --smoke
dotnet run --project experiments/SurfaceProbe -c Release --no-build -- waveform-gpu 1280 720 1000000 --smoke

# CPU-only mutation, intentionally excluding unsafe native handles. Run from the project.
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '0'
$env:VIEWPORTFORGE_DESKTOP_TESTS = '0'
dotnet tool restore
$project = Join-Path $repo 'experiments/SurfaceProbe'
if (-not (Test-Path -LiteralPath $project -PathType Container)) { throw 'Project missing' }
Push-Location -LiteralPath $project
try { dotnet stryker --config-file ../../waveform-stryker-config.json --output (Join-Path $run 'mutation') }
finally { Pop-Location }
# Rebuild normal outputs after mutation assembly instrumentation/restoration.
dotnet build -c Release --no-restore
dotnet test tests/ViewportForge.ExperimentTests -c Release --no-build

# Run timing alone after other qualification jobs have finished.
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release --artifacts-path (Join-Path $run 'benchmark-host') -- --filter '*WaveformInteractionBenchmarks*' --job short --artifacts (Join-Path $run 'bdn')

# Dedicated RID locks preserve the canonical non-AOT dependency graph.
dotnet publish experiments/SurfaceProbe -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -p:RestoreLockedMode=true -o (Join-Path $run 'aot')
dotnet restore --locked-mode
& (Join-Path $run 'aot/SurfaceProbe.exe') waveform-skia 1280 720 1000000 --smoke
& (Join-Path $run 'aot/SurfaceProbe.exe') waveform-gpu 1280 720 1000000 --smoke
```

Check exit status after every command; a shell block is not an aggregated pass claim.
The CPU test run deliberately skips physical/desktop cases. The waveform smoke submits
frames and checks commands/resize/ownership, but does not measure presentation latency.
Omit `--smoke` for interactive use. Capture a smoke only after its `capture-ready` line;
fixed startup sleeps can capture incomplete UI.

Linux uses the same restore/build/test commands with a native Linux checkout/output
directory, accessible X11/XWayland (`DISPLAY`) and required native dependencies from
decision-reproduction.md. To explicitly exercise software Vulkan set
`VIEWPORTFORGE_NATIVE_GPU_TESTS=1` and `VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=1`; label it
software, never physical qualification. For Linux AOT substitute `linux-x64`,
`locks/packages.linux-x64.aot.lock.json` and executable `SurfaceProbe`. Startup scale
1.5 uses `AVALONIA_SCREEN_SCALE_FACTORS=1 AVALONIA_GLOBAL_SCALE_FACTOR=1.5`.
Native Wayland and macOS are unqualified. See frame-preparation-results.md for exact
tool versions, traceability, measured scope and open gates.
