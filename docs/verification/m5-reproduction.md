# Reproduce M5

Use the pinned .NET SDK and an existing checkout root. Bulk output goes to a unique
existing artifact directory; replace the example run suffix for independent runs.

```powershell
if (-not (Test-Path -LiteralPath 'src/ViewportForge.Data' -PathType Container)) { throw 'Use checkout root' }
$root = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:/Artifacts' }
if (-not (Test-Path -LiteralPath $root -PathType Container)) { throw 'Artifact root missing' }
$run = Join-Path $root ('ViewportForge/m5-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
dotnet tool restore
dotnet restore ViewportForge.slnx --locked-mode --artifacts-path "$run/build"
dotnet build ViewportForge.slnx -c Release --no-restore --artifacts-path "$run/build"
dotnet test ViewportForge.slnx -c Release --no-build --artifacts-path "$run/build" --collect:'XPlat Code Coverage' --logger trx --results-directory "$run/coverage"
dotnet reportgenerator "-reports:$run/coverage/**/coverage.cobertura.xml" "-targetdir:$run/summary" -reporttypes:JsonSummary
dotnet "$run/build/bin/DigitalTimingViewer/release/DigitalTimingViewer.dll" --smoke --events 10000 --width 8
dotnet "$run/build/bin/GalleryAutomationProbe/release/GalleryAutomationProbe.dll" "$run/build/bin/DigitalTimingViewer/release/DigitalTimingViewer.dll" --timing
```

Physical tests are opt-in: set VIEWPORTFORGE_NATIVE_GPU_TESTS=1,
VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=0 and VIEWPORTFORGE_DESKTOP_TESTS=1 only on the
intended available hardware/desktop. Windows viewer/probe add `--gpu` to exercise
the native child surface. Linux software testing must explicitly allow software
and remains separate from physical qualification. Never infer display latency from
frame or queue counters.

DigitalDataProbe/README.md specifies the100M fixture/oracle and BDN commands.
DigitalTimingViewer/README.md specifies mapped input and exact tick semantics.
Mutation configs run from their src projects with isolated reports/session output,
two workers and the pinned tool. The Data campaign used normal DataTests bin/obj for
its initial build; serialize access to those outputs, rebuild normal assemblies
afterward, and use --artifacts-path for independent qualification. The controller
campaign additionally isolated bin/obj. Retain statuses, seeds and source hashes; see
m5-data-results.md and m5-controller-results.md for executed campaigns.

Every AOT publish/restore must propagate
`-p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json` (use linux-x64 on Linux)
through references. Publish into a separate artifact path, then restore normal
`--locked-mode` and verify canonical lock hashes are unchanged. Do not reuse mutation
instrumented binaries for normal tests.

With the existing pinned documentation environment:

```powershell
if (-not (Test-Path -LiteralPath 'artifacts/docs-venv/Scripts' -PathType Container)) { throw 'Prepare pinned docs tooling' }
& artifacts/docs-venv/Scripts/strictdoc.exe export docs/requirements --formats html --output-dir "$run/strictdoc"
& artifacts/docs-venv/Scripts/sphinx-build.exe -W -b html docs/sphinx "$run/sphinx"
```
