# Reproducing the bounded M3 glyph cache

Run from the checkout root. Requires the pinned .NET SDK, restored native Avalonia/
Skia dependencies, and the platform native compiler/linker for AOT. Native desktop
checks are opt-in and distinct from physical-GPU qualification.

```powershell
if (-not (Test-Path -LiteralPath 'src/ViewportForge.Text' -PathType Container)) { throw 'Use checkout root' }
$artifactRoot = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (-not (Test-Path -LiteralPath $artifactRoot -PathType Container)) { throw 'Artifact root unavailable' }
$run = Join-Path $artifactRoot ('ViewportForge/windows-x64/m3-glyph-' + (Get-Date -Format yyyyMMdd-HHmmss))
if (Test-Path -LiteralPath $run) { throw 'Run already exists' }
New-Item -ItemType Directory -Path $run | Out-Null
Get-PSDrive -Name C,E | Select-Object Name,Free

dotnet restore ViewportForge.slnx --locked-mode
dotnet build ViewportForge.slnx -c Release --no-restore
dotnet test tests/ViewportForge.GlyphTests -c Release --no-build --collect:'XPlat Code Coverage' --logger trx --results-directory (Join-Path $run 'core-coverage')
# No desktop opt-in: native tests explicitly skip, not GPU qualification.
dotnet test ViewportForge.slnx -c Release --no-build
# A real desktop is required for the following native group.
$previousDesktop = $env:VIEWPORTFORGE_DESKTOP_TESTS
$env:VIEWPORTFORGE_DESKTOP_TESTS = '1'
try {
    dotnet test ViewportForge.slnx -c Release --no-build --collect:'XPlat Code Coverage' --logger trx --results-directory (Join-Path $run 'native-coverage')
} finally { $env:VIEWPORTFORGE_DESKTOP_TESTS = $previousDesktop }

dotnet run --project samples/InteractiveGallery -c Release --no-build -- --smoke
dotnet run --project samples/InteractiveGallery -c Release --no-build
```

The gallery now displays a pinned Noto Sans engineering annotation after geometry.
The smoke asserts native text draw calls and 32 warm label preparations without
new glyph rasterization. The label is integer physical white text, not an axis-
label layout engine. Input-to-display latency and WebGPU text are not measured.
Close the ordinary interactive gallery before continuing commands.

```powershell
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release --artifacts-path (Join-Path $run 'benchmark-host') -- --filter '*GlyphCacheBenchmarks*' --job short --artifacts (Join-Path $run 'bdn')

dotnet tool restore
$sdkFolder = Join-Path (Split-Path (Get-Command dotnet).Source -Parent) ('sdk/' + (dotnet --version))
if (-not (Test-Path -LiteralPath $sdkFolder -PathType Container)) { throw 'SDK unavailable' }
$msbuild = Join-Path $sdkFolder 'MSBuild.dll'
$previousMsbuild = $env:MSBUILD_EXE_PATH
$env:MSBUILD_EXE_PATH = $msbuild
if (-not (Test-Path -LiteralPath 'src/ViewportForge.Text' -PathType Container)) { throw 'Text project unavailable' }
Push-Location src/ViewportForge.Text
try {
    dotnet stryker --config-file ../../m3-glyph-stryker-config.json --msbuild-path $msbuild --output (Join-Path $run 'mutation')
    if ($LASTEXITCODE) { throw 'Mutation tool failed' }
} finally { Pop-Location; $env:MSBUILD_EXE_PATH = $previousMsbuild }
dotnet build tests/ViewportForge.GlyphTests -c Debug --no-restore --no-incremental
dotnet test tests/ViewportForge.GlyphTests -c Release

dotnet publish samples/InteractiveGallery -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -p:RestoreLockedMode=true --artifacts-path (Join-Path $run 'aot-host') -o (Join-Path $run 'aot')
$publishedLicense = Join-Path $run 'aot/Assets/Fonts/OFL.txt'
if ((Get-FileHash -LiteralPath $publishedLicense).Hash -ne (Get-FileHash -LiteralPath 'src/ViewportForge.Avalonia/Assets/Fonts/OFL.txt').Hash) { throw 'Published license mismatch' }
$process = Start-Process -FilePath (Join-Path $run 'aot/InteractiveGallery.exe') -ArgumentList '--smoke' -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run 'aot-smoke.log') -RedirectStandardError (Join-Path $run 'aot-smoke.err')
if (-not $process.WaitForExit(30000)) { throw 'AOT smoke timeout' }
if ($process.ExitCode) { throw 'AOT smoke failed' }
Get-Content -LiteralPath (Join-Path $run 'aot-smoke.log')
dotnet restore ViewportForge.slnx --locked-mode
```

Font provenance: inspect Assets/Fonts/provenance.json and OFL.txt. Do not fetch a
moving main-branch font or copy a system font for deterministic acceptance. Binary
TTF and notice checks belong to the native fixture. Published notice equality is
not a full native runtime/license audit.

Linux: use native Linux source/build storage, the pinned SDK, distro Avalonia/Skia
native prerequisites and an X11 display. Repeat GlyphTests and TextTests with
VIEWPORTFORGE_DESKTOP_TESTS=1. Publish with linux-x64 and the committed separate
locks/packages.linux-x64.aot.lock.json profile; never overwrite canonical locks.
Recheck normal --locked-mode restore afterward. Keep AOT/intermediates on the native
filesystem rather than assuming E: exFAT supports native Linux link semantics.

For a capture, start the gallery at AVALONIA_GLOBAL_SCALE_FACTOR=1.5 and wait for
capture-ready output before capturing the named window. The smoke prints client
size and scaling; compare those extents with the captured image. An oversized
scaled window was partly clipped by the available capture surface during this run,
so the sample now starts at a smaller height and leaves footer ink padding. A draw
counter alone does not prove the annotation appears in the captured image. Optional
VIEWPORTFORGE_TEXT_TRACE=1 logs the first annotation matrix/clip without markers.

```powershell
if (-not (Test-Path -LiteralPath 'artifacts/docs-venv/Scripts' -PathType Container)) { throw 'Prepare pinned docs tooling first' }
& artifacts/docs-venv/Scripts/strictdoc.exe export docs/requirements --formats html --output-dir (Join-Path $run 'strictdoc')
& artifacts/docs-venv/Scripts/sphinx-build.exe -W -b html docs/sphinx (Join-Path $run 'sphinx')
```

GPU texture atlas, uploads, eviction, ordered glyph instancing, device loss and real
presentation/input latency remain separate qualification work. Native glyph-frame
mutation is not claimed: the current native test owns one process-wide dispatcher,
so a mutation campaign needs a persistent fixture or separate process per mutant
rather than reinitializing Avalonia in a reused test host.
