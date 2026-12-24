# Reproduce the composition and engineering decision experiment

Use an existing checkout, pinned SDK10.0.404, and the package locks. No push or CI dispatch
is part of this procedure. Read README/AGENTS and decision-results.md before interpreting
software GPU or smoke results. All flags shown are supported entry points.

## Windows

```powershell
$repo = (Get-Location).Path
if (-not (Test-Path -LiteralPath (Join-Path $repo 'experiments/CompositionProbe') -PathType Container)) { throw 'Use checkout root' }
$artifactRoot = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (-not (Test-Path -LiteralPath $artifactRoot -PathType Container)) { throw 'Artifact root unavailable' }
$parent = Join-Path $artifactRoot 'ViewportForge'
if (-not (Test-Path -LiteralPath $parent -PathType Container)) { New-Item -ItemType Directory -Path $parent | Out-Null }
$run = Join-Path $parent ('decision-' + (Get-Date -Format yyyyMMdd-HHmmss))
if (Test-Path -LiteralPath $run) { throw 'Use a unique run path' }
New-Item -ItemType Directory -Path $run | Out-Null
Get-PSDrive C,E | Select-Object Name,Free

dotnet --version
dotnet restore ViewportForge.slnx --locked-mode
dotnet run --project tools/QualificationRunner -c Release -- --gpu --desktop --decision
# The runner makes its own unique run, records commands, coverage and source hashes.
# --gpu requires an integrated/discrete adapter. Desktop/composition are separate process checks.

dotnet run --project experiments/CompositionProbe -c Release -- --webgpu --smoke
dotnet run --project experiments/SurfaceProbe -c Release -- waveform-gpu 1280 720 1000000 --smoke
dotnet run --project experiments/SurfaceProbe -c Release -- waveform-skia 1280 720 1000000 --smoke
# Omit --smoke for interactive use; the waveform supports up to10M samples.

# Serialize benchmark campaigns with other substantial jobs on this workstation.
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release -- --query-probe 1000000
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release -- --query-probe 10000000
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release --artifacts-path (Join-Path $run 'bdn-host') -- --filter '*EngineeringBenchmarks*' --job short --artifacts (Join-Path $run 'bdn')
# Check that all four BDN rows contain measurements, not NA, regardless of process exit code.

$model = Join-Path $repo 'experiments/EngineeringModel'
if (-not (Test-Path -LiteralPath $model -PathType Container)) { throw 'Model project unavailable' }
dotnet tool restore
Push-Location -LiteralPath $model
try { dotnet stryker --config-file ../../engineering-stryker-config.json --output (Join-Path $run 'model-mutation') }
finally { Pop-Location }
# If Stryker reports assembly restore/file-lock trouble, rebuild normal outputs before reuse.
dotnet build tests/ViewportForge.EngineeringTests -c Release --no-restore --no-incremental
dotnet test tests/ViewportForge.EngineeringTests -c Release --no-build

# RID/AOT locks are deliberately distinct from canonical non-AOT package locks.
dotnet publish experiments/CompositionProbe -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -p:RestoreLockedMode=true --artifacts-path (Join-Path $run 'aot-build') -o (Join-Path $run 'aot-composition')
dotnet publish experiments/SurfaceProbe -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -p:RestoreLockedMode=true --artifacts-path (Join-Path $run 'aot-build') -o (Join-Path $run 'aot-surface')
& (Join-Path $run 'aot-composition/CompositionProbe.exe') --webgpu --smoke
& (Join-Path $run 'aot-surface/SurfaceProbe.exe') waveform-gpu 1280 720 1000000 --smoke
& (Join-Path $run 'aot-surface/SurfaceProbe.exe') waveform-skia 1280 720 1000000 --smoke
dotnet restore ViewportForge.slnx --locked-mode
```

Before running each published executable verify its containing output directory exists.
PowerShell does not always terminate automatically for a failed native-process exit;
check actual exit codes. SharpGen.Runtime produces an IL2104 trim warning in the optional
Vortice composition app. Passing these AOT cases does not qualify every binding operation.

Earlier composition spike publishes omitted the RID lock override and mutated canonical
locks. They were repaired with explicit normal force-evaluation, and separate committed
RID locks were generated/verified. Use the commands above, not historical predecessor
publish blocks in the experiment's evidence README. Force-evaluation is for an intentional
dependency/profile update, not the normal reproducible build path.

## Linux x64

Use a native Linux filesystem, accessible X11/XWayland DISPLAY, the pinned SDK and Dawn's
actual C++/unwind runtime dependencies. The available WSL environment selected CPU
llvmpipe, so it cannot qualify a physical GPU. Native Wayland and imported DXGI composition
are not Linux features of this experiment.

```bash
repo=/path/to/existing/ViewportForge
out=/path/to/existing/native-linux-artifacts
if [ ! -d "$repo" ] || [ ! -d "$out" ]; then exit 1; fi
cd "$repo" || exit 1
if [ ! -f global.json ]; then exit 1; fi
dotnet --version
dotnet build ViewportForge.slnx -c Release -p:RestoreLockedMode=true
VIEWPORTFORGE_NATIVE_GPU_TESTS=1 VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=1 \
 dotnet test tests/ViewportForge.ExperimentTests -c Release --no-build --collect:'XPlat Code Coverage' --results-directory "$out/native-coverage"
dotnet test tests/ViewportForge.EngineeringTests -c Release --no-build --collect:'XPlat Code Coverage' --results-directory "$out/model-coverage"
for mode in waveform-skia waveform-gpu; do
 AVALONIA_SCREEN_SCALE_FACTORS=1 AVALONIA_GLOBAL_SCALE_FACTOR=1.5 \
  dotnet run --project experiments/SurfaceProbe -c Release -- "$mode" 1280 720 1000000 --smoke || exit 1
done
dotnet publish experiments/SurfaceProbe -c Release -r linux-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.linux-x64.aot.lock.json -p:RestoreLockedMode=true --artifacts-path "$out/aot-build" -o "$out/aot-surface"
"$out/aot-surface/SurfaceProbe" waveform-skia 1280 720 1000000 --smoke
"$out/aot-surface/SurfaceProbe" waveform-gpu 1280 720 1000000 --smoke
```

If native runtimes were extracted into an isolated checked directory, set LD_LIBRARY_PATH
for these processes only. Ubuntu24.04 trial used libc++1-18,libc++abi1-18,libunwind-18.
Use VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=0 for physical native-test qualification and retain
adapter information. Startup scale overrides do not test live monitor transitions.

Documentation: in an existing checked environment with docs/tooling-lock.txt dependencies,
run `strictdoc export docs/requirements/viewportforge.sdoc --output-dir <checked-run>/requirements`
and `python -m sphinx -W -b html docs/sphinx <checked-run>/sphinx`. Verify parent directories
before use. Python is required third-party documentation tooling, not application automation.

Optional4K copy-volume scenario (Windows): after checking the checkout directory as above,
run `dotnet run --project experiments/CompositionProbe -c Release -- --webgpu --4k --smoke`.
The same flags run on the published CompositionProbe.exe. This fixes the shared image at
3840x2160 even when the actual window is smaller; it is not4K-display qualification.
