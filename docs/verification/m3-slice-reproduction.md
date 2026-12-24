# Reproducing the first M3 interactive slice

Run from the checkout root. Large outputs belong under CODEX_ARTIFACT_ROOT or the
existing E: artifact volume; do not use these commands to delete earlier runs.

```powershell
if (-not (Test-Path -LiteralPath 'src/ViewportForge.Interaction' -PathType Container)) { throw 'Use checkout root' }
$root = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (-not (Test-Path -LiteralPath $root -PathType Container)) { throw 'Artifact root unavailable' }
$run = Join-Path $root ('ViewportForge/windows-x64/m3-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
if (Test-Path -LiteralPath $run) { throw 'Run already exists' }
New-Item -ItemType Directory -Path $run | Out-Null
Get-PSDrive -Name C,E | Select-Object Name,Free

dotnet restore ViewportForge.slnx --locked-mode
dotnet build ViewportForge.slnx -c Release --no-restore
dotnet test tests/ViewportForge.InteractionTests -c Release --no-build --collect:'XPlat Code Coverage' --logger trx --results-directory (Join-Path $run 'interaction-coverage')
dotnet test tests/ViewportForge.RenderingTests -c Release --no-build --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'rendering-coverage')
dotnet test tests/ViewportForge.ExperimentTests -c Release --no-build
dotnet test tests/ViewportForge.EngineeringTests -c Release --no-build
dotnet test tests/ViewportForge.TextTests -c Release --no-build --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'text-coverage')
dotnet run --project samples/InteractiveGallery -c Release --no-build -- --smoke
dotnet run --project samples/InteractiveGallery -c Release --no-build
```

Middle/right drag pans, wheel zooms at the cursor, left click selects, R resets,
Ctrl+Z/Y undo/redo. Close the interactive window to continue. This baseline draws
through Avalonia's Skia lease; it is not a WebGPU presentation benchmark. Current
smoke invokes typed operations and resize, not synthetic native pointer events.

```powershell
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release -- --filter '*ViewportInteractionBenchmarks*' --job short --artifacts (Join-Path $run 'bdn')
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release -- --interaction-probe

dotnet tool restore
$sdkFolder = Join-Path (Split-Path (Get-Command dotnet).Source -Parent) ('sdk/' + (dotnet --version))
if (-not (Test-Path -LiteralPath $sdkFolder -PathType Container)) { throw 'SDK unavailable' }
$msbuild = Join-Path $sdkFolder 'MSBuild.dll'
$previousMsbuild = $env:MSBUILD_EXE_PATH
$env:MSBUILD_EXE_PATH = $msbuild
try {
    foreach ($name in @('Interaction','Avalonia')) {
        $project = Join-Path 'src' ('ViewportForge.' + $name)
        if (-not (Test-Path -LiteralPath $project -PathType Container)) { throw 'Project unavailable' }
        $config = if ($name -eq 'Interaction') { '../../m3-interaction-stryker-config.json' } else { '../../m3-publication-stryker-config.json' }
        Push-Location $project
        try {
            dotnet stryker --config-file $config --msbuild-path $msbuild --output (Join-Path $run ('mutation-' + $name))
            if ($LASTEXITCODE) { throw 'Mutation tool failed' }
        } finally { Pop-Location }
    }
} finally { $env:MSBUILD_EXE_PATH = $previousMsbuild }
# Rebuild original test outputs after mutation instrumentation/restore warnings.
dotnet build tests/ViewportForge.InteractionTests -c Debug --no-restore --no-incremental
dotnet test tests/ViewportForge.InteractionTests -c Release

dotnet publish samples/InteractiveGallery -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -p:RestoreLockedMode=true --artifacts-path (Join-Path $run 'aot-host') -o (Join-Path $run 'aot')
$process = Start-Process -FilePath (Join-Path $run 'aot/InteractiveGallery.exe') -ArgumentList '--smoke' -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run 'aot-smoke.log') -RedirectStandardError (Join-Path $run 'aot-smoke.err')
if (-not $process.WaitForExit(30000)) { throw 'AOT smoke timeout' }
if ($process.ExitCode) { throw 'AOT smoke failed' }
Get-Content -LiteralPath (Join-Path $run 'aot-smoke.log')
dotnet restore ViewportForge.slnx --locked-mode
```

Linux: use a native Linux source/build directory and .NET 10.0.404. Supply the
normal native dependencies required by Avalonia/Skia for the installed distro and
an X11 display. Use `linux-x64` and `locks/packages.linux-x64.aot.lock.json` for AOT.
Run the same tests and `InteractiveGallery.dll --smoke`. Set
`AVALONIA_GLOBAL_SCALE_FACTOR=1.5` to repeat the startup-scale check. Capture only
after the `capture-ready` output; a fixed startup delay can capture an incomplete
window. WSL software composition is not physical Linux GPU qualification.

Documentation tools (pinned by docs/tooling-lock.txt):

```powershell
if (-not (Test-Path -LiteralPath 'artifacts/docs-venv/Scripts' -PathType Container)) { throw 'Prepare the pinned docs virtual environment first' }
& artifacts/docs-venv/Scripts/strictdoc.exe export docs/requirements --formats html --output-dir (Join-Path $run 'strictdoc')
& artifacts/docs-venv/Scripts/sphinx-build.exe -W -b html docs/sphinx (Join-Path $run 'sphinx')
```

Do not equate a completed command, offscreen submission or averaged CPU benchmark
with display latency. See m3-slice-results.md for scope, seeds and limitations.

Text native coverage runs in a dedicated test process because older experiment tests
can initialize Avalonia's global dispatcher before native startup. Opt in explicitly:

```powershell
if (-not (Test-Path -LiteralPath 'tests/ViewportForge.TextTests' -PathType Container)) { throw 'Use checkout root' }
$env:VIEWPORTFORGE_DESKTOP_TESTS = '1'
try {
    dotnet test tests/ViewportForge.TextTests -c Release --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'text-native-coverage')
} finally { Remove-Item Env:VIEWPORTFORGE_DESKTOP_TESTS -ErrorAction SilentlyContinue }
```

Run the text input mutation campaign from experiments/TextProbe with
`../../m3-text-stryker-config.json`, the same SDK MSBuild override and a separate
output directory. It targets validation, not native raster FFI or the assertion
harness. Rebuild normal Debug outputs for TextTests afterward. On Linux use the
same desktop opt-in and a working X11 display; it is not physical GPU qualification.
