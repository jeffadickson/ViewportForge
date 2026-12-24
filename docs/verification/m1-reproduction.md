# Reproducing the bounded M1 trial

Run from an existing checkout. SDK10.0.404 and locked packages are required. Read
README.md and AGENTS.md; bulk outputs belong in a unique checked artifact directory.
No push or CI dispatch is part of these commands.

## Windows

```powershell
$repo = (Get-Location).Path
if (-not (Test-Path -LiteralPath (Join-Path $repo 'experiments/SurfaceProbe') -PathType Container)) { throw 'Use the checkout root' }
$artifactRoot = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (-not (Test-Path -LiteralPath $artifactRoot -PathType Container)) { throw 'Artifact root unavailable' }
$run = Join-Path $artifactRoot ('ViewportForge/windows-x64/m1-' + (Get-Date -Format yyyyMMdd-HHmmss))
if (-not (Test-Path -LiteralPath $run -PathType Container)) { New-Item -ItemType Directory -Path $run | Out-Null }
Get-PSDrive C,E | Select-Object Name,Free

dotnet --version
dotnet restore ViewportForge.slnx --locked-mode
dotnet run --project tools/QualificationRunner -c Release -- --gpu --desktop
# QualificationRunner creates its own unique run and records exact commands/source hashes.

$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '0'
$env:VIEWPORTFORGE_DESKTOP_TESTS = '0'
dotnet test tests/ViewportForge.ExperimentTests -c Release --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'coverage-cpu')
dotnet tool restore
dotnet stryker --config-file stryker-config.json --output (Join-Path $run 'mutation')

# Do not run benchmarks concurrently with other qualification/build/mutation jobs.
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release --artifacts-path (Join-Path $run 'bdn-host') -- --filter '*RawGpuBenchmarks*' --job short --artifacts (Join-Path $run 'benchmarkdotnet')

dotnet publish experiments/SurfaceProbe -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -p:RestoreLockedMode=true --artifacts-path (Join-Path $run 'aot-build') -o (Join-Path $run 'aot-publish')
$exe = Join-Path $run 'aot-publish/SurfaceProbe.exe'
if (-not (Test-Path -LiteralPath (Split-Path $exe) -PathType Container)) { throw 'AOT output missing' }
& $exe raw-check 1024 512 16384 120 --uploaded
& $exe native 1280 720 16384 3 --smoke --uploaded
& $exe avalonia-gpu 1280 720 16384 120 --smoke --uploaded
& $exe avalonia-skia 1280 720 16384 120 --smoke --uploaded
dotnet restore ViewportForge.slnx --locked-mode
```

The qualifier sets native/desktop opt-ins explicitly, overriding inherited shell flags.
CPU-only tests skip five native-GPU tests and one real-HWND test. `--gpu` requires an
integrated/discrete GPU and rejects a software adapter. Compare each actual exit status;
PowerShell does not automatically stop on nonzero native-process exits in every configuration.
BenchmarkDotNet can return zero with NA results: verify all four result rows contain
measurements and no failed benchmark before accepting the report.

## Linux x64

Keep build outputs on a native Linux filesystem. The source trial used an isolated
SDK10.0.404 and process-local native runtime search paths; do not copy Windows build outputs.
Dawn needs the matching C++/unwind libraries (Ubuntu24.04 trial: libc++1-18,
libc++abi1-18, libunwind-18 version18.1.3-1ubuntu1). X11 requires libX11.so.6 and access
to DISPLAY; Avalonia/Skia additionally needs the normal desktop/font/native dependencies.
Use ldd against the packaged native libraries to diagnose actual missing dependencies.

```bash
repo=/path/to/existing/ViewportForge
if [ ! -d "$repo" ]; then exit 1; fi
cd "$repo" || exit 1
if [ ! -f global.json ]; then exit 1; fi
out=/path/to/checked/native-linux-artifacts
if [ ! -d "$out" ]; then exit 1; fi

dotnet --version
dotnet build ViewportForge.slnx -c Release -p:RestoreLockedMode=true
# Software correctness scope is explicit; this does not qualify physical hardware.
VIEWPORTFORGE_NATIVE_GPU_TESTS=1 VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=1 \
 dotnet test tests/ViewportForge.ExperimentTests -c Release --no-build --collect:'XPlat Code Coverage' --results-directory "$out/coverage"
for mode in native avalonia-skia avalonia-gpu; do
 duration=120
 if [ "$mode" = native ]; then duration=3; fi
 dotnet run --project experiments/SurfaceProbe -c Release -- "$mode" 1280 720 16384 "$duration" --smoke --uploaded || exit 1
done
for scale in 1.5 2; do
 for mode in avalonia-skia avalonia-gpu; do
  AVALONIA_SCREEN_SCALE_FACTORS=1 AVALONIA_GLOBAL_SCALE_FACTOR="$scale" \
   dotnet run --project experiments/SurfaceProbe -c Release -- "$mode" 1280 720 16384 120 --smoke --uploaded || exit 1
 done
done

dotnet publish experiments/SurfaceProbe -c Release -r linux-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.linux-x64.aot.lock.json -p:RestoreLockedMode=true --artifacts-path "$out/aot-build" -o "$out/aot-publish"
"$out/aot-publish/SurfaceProbe" raw-reference 1024 512 16384 120 --uploaded
"$out/aot-publish/SurfaceProbe" native 1280 720 16384 3 --smoke --uploaded
"$out/aot-publish/SurfaceProbe" avalonia-gpu 1280 720 16384 120 --smoke --uploaded
"$out/aot-publish/SurfaceProbe" avalonia-skia 1280 720 16384 120 --smoke --uploaded
```

On a physical Linux workstation use `raw-check` instead of `raw-reference`, and set
VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=0 for native tests. A physical qualification cannot be
replaced with the software flag. Native Wayland, macOS and multi-adapter commands do not
exist yet. Switches currently follow all numeric positional arguments.

For docs, reuse a checked environment containing docs/tooling-lock.txt dependencies:
`strictdoc export docs/requirements/viewportforge.sdoc --output-dir <checked-run>/strictdoc`
and `python -m sphinx -W -b html docs/sphinx <checked-run>/sphinx`. Verify both paths'
parents before invoking. Python is used for required third-party documentation tools only.
