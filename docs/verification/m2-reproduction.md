# Reproduce M2 acceptance

Use the existing checkout, pinned SDK 10.0.404 and checked-in normal/RID package locks.
No push, merge, package publication or CI dispatch is part of this procedure.

```powershell
if (-not (Test-Path -LiteralPath 'src/ViewportForge.Core' -PathType Container)) { throw 'Use checkout root' }
$root = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (-not (Test-Path -LiteralPath $root -PathType Container)) { throw 'Artifact root missing' }
$run = Join-Path $root ('ViewportForge-M2-' + (Get-Date -Format yyyyMMdd-HHmmss))
if (Test-Path -LiteralPath $run) { throw 'Use a unique run directory' }
New-Item -ItemType Directory -Path $run | Out-Null
Get-PSDrive C,E | Select-Object Name,Free
dotnet restore ViewportForge.slnx --locked-mode
dotnet build ViewportForge.slnx -c Release --no-restore
dotnet test tests/ViewportForge.RenderingTests -c Release --no-build --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'cpu-coverage')
dotnet test tests/ViewportForge.ExperimentTests -c Release --no-build
dotnet test tests/ViewportForge.EngineeringTests -c Release --no-build

# Explicit physical GPU and Windows HWND scope. Opt-out tests are skipped, not passed as mocks.
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '1'
$env:VIEWPORTFORGE_ALLOW_SOFTWARE_GPU = '0'
$env:VIEWPORTFORGE_DESKTOP_TESTS = '1'
dotnet test tests/ViewportForge.RenderingTests -c Release --no-build --collect:'XPlat Code Coverage' --results-directory (Join-Path $run 'physical-coverage')
dotnet test tests/ViewportForge.ExperimentTests -c Release --no-build

# Mutation is CPU-only. Explicit SDK MSBuild avoids a stale VS/.NET Framework resolver.
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '0'
$env:VIEWPORTFORGE_DESKTOP_TESTS = '0'
dotnet tool restore
$sdkFolder = Join-Path (Split-Path (Get-Command dotnet).Source -Parent) ('sdk/' + (dotnet --version))
if (-not (Test-Path -LiteralPath $sdkFolder -PathType Container)) { throw 'SDK folder missing' }
$msbuild = Join-Path $sdkFolder 'MSBuild.dll'
$previousMsbuild = $env:MSBUILD_EXE_PATH
$env:MSBUILD_EXE_PATH = $msbuild
try {
    foreach ($project in @('Core','Rendering','Reference')) {
        $directory = Join-Path 'src' ('ViewportForge.' + $project)
        if (-not (Test-Path -LiteralPath $directory -PathType Container)) { throw 'Project missing' }
        Push-Location -LiteralPath $directory
        try {
            $config = '../../m2-' + $project.ToLowerInvariant() + '-stryker-config.json'
            dotnet stryker --config-file $config --msbuild-path $msbuild --output (Join-Path $run ('mutation-' + $project))
            if ($LASTEXITCODE -ne 0) { throw 'Mutation tool failed' }
        } finally { Pop-Location }
    }
} finally { $env:MSBUILD_EXE_PATH = $previousMsbuild }
# Rebuild normal assemblies after instrumentation, including any restore warning.
dotnet build tests/ViewportForge.RenderingTests -c Debug --no-restore --no-incremental
dotnet build ViewportForge.slnx -c Release --no-restore

# Run timing after other qualification jobs finish.
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release --artifacts-path (Join-Path $run 'cpu-host') -- --filter '*FoundationCpuBenchmarks*' --job short --artifacts (Join-Path $run 'cpu-bdn')
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '1'
dotnet run --project benchmarks/ViewportForge.Benchmarks -c Release --artifacts-path (Join-Path $run 'gpu-host') -- --filter '*FoundationGpuBenchmarks*' --job short --artifacts (Join-Path $run 'gpu-bdn')
dotnet run --project samples/PrimitiveGallery -c Release --no-build -- webgpu 1280 720 4096 120 --hardware
dotnet run --project samples/PrimitiveGallery -c Release --no-build -- webgpu 3840 2160 4096 120 --hardware
dotnet run --project samples/PrimitiveGallery -c Release --no-build -- webgpu 7680 4320 4096 30 --hardware
dotnet run --project samples/PrimitiveGallery -c Release --no-build -- webgpu 1280 720 4096 120 --hardware --clipped
# Malformed syntax must return validation exit2 rather than an unhandled runtime exception.
dotnet run --project samples/PrimitiveGallery -c Release --no-build -- reference not-a-number 16 1 1
# Expected LASTEXITCODE=2; also test an integer larger than Int32.MaxValue.

# Dedicated RID locks apply to the sample and every referenced library.
dotnet publish samples/PrimitiveGallery -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -p:RestoreLockedMode=true --artifacts-path (Join-Path $run 'aot-host') -o (Join-Path $run 'aot')
dotnet restore ViewportForge.slnx --locked-mode
foreach ($backend in @('reference','skia','webgpu')) {
    & (Join-Path $run 'aot/PrimitiveGallery.exe') $backend 320 180 256 30
}
# Optional explicit diagnostic readback/export. Existing files are not overwritten.
& (Join-Path $run 'aot/PrimitiveGallery.exe') webgpu 320 180 256 1 --hardware ("--export=" + (Join-Path $run 'gallery.png'))
```

Check each command's exit status; a pasted shell block does not aggregate success. Native
benchmark setup deliberately fails without opt-in; verify actual BDN rows, not a zero
runner exit containing NA. ShortRun is only three measured iterations; its uncertainty
must accompany any comparison. All GPU timings above include CPU encoding/submission
and queue completion, never presentation or isolated GPU timestamps.

Linux: use a native Linux checkout and output directory, pinned SDK, Vulkan loader/driver
and Skia's system Fontconfig dependencies. The matching libSkiaSharp.so and Dawn runtime
are delivered by locked NuGet assets. Use the same build/test/gallery commands. To
explicitly qualify software Vulkan set VIEWPORTFORGE_NATIVE_GPU_TESTS=1 and
VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=1, then label results software. --hardware must reject
llvmpipe. For AOT substitute linux-x64, locks/packages.linux-x64.aot.lock.json and the
extensionless PrimitiveGallery executable. Canonical normal restore must still pass.
The recorded run uses WSL Ubuntu 24.04 llvmpipe and explicitly documents that limit.

Real documentation tooling: install docs/tooling-lock.txt into an isolated environment,
then run `strictdoc export docs/requirements --formats html --output-dir <run>/requirements`
and `sphinx-build -W -b html docs/sphinx <run>/sphinx`. Both output parents must exist.
No physical Linux/macOS, compositor, live-DPI or presentation-latency claim follows.
