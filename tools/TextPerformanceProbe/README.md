# Native text qualification probe

This opt-in workstation tool compares completed offscreen rendering through the
public WebGPU backend, the current Skia cached-image adapter (CPU/GPU), and a
secondary native Skia positioned-text-blob reference (CPU/GPU). It uses pinned
Noto Sans, white source-over text on opaque black, integer physical baselines and
real Avalonia shaping. Skia GPU is an actual leased GRContext; no raster fallback
is labelled GPU. Its platform renderer string is recorded.

Shaping is measured separately. The changing scenario draws32 preprepared variants;
it does not include reshaping in frame time. Native Skia uses one shared typeface
per case; its first preparation sample includes loading that font. Current-image
and native-blob preparation have different ownership/work and are not interchangeable.

```powershell
if (-not (Test-Path -LiteralPath 'tools/TextPerformanceProbe' -PathType Container)) { throw 'Use checkout root' }
$root = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:/Artifacts' }
if (-not (Test-Path -LiteralPath $root -PathType Container)) { throw 'Artifact root missing' }
$run = Join-Path $root ('ViewportForge/text-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$data = Join-Path $run 'managed'
New-Item -ItemType Directory -Path $data | Out-Null
dotnet restore tools/TextPerformanceProbe --locked-mode --artifacts-path "$run/build"
dotnet build tools/TextPerformanceProbe -c Release --no-restore --artifacts-path "$run/build" -t:Rebuild
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS = '1'
$env:VIEWPORTFORGE_ALLOW_SOFTWARE_GPU = '0'
dotnet "$run/build/bin/TextPerformanceProbe/release/TextPerformanceProbe.dll" --output $data
```

`--quick` is a functional smoke with3warmups/8samples; it is not performance
qualification. `--preview` retains the visible window after the run. Ordinary
profile: up to60warmups, at least10, stopping after250ms; up to240measured frames,
at least12, stopping after1000ms of measured drawing. Each of three rounds reverses
backend order on the alternate round. Actual counts are in every result. Low-count
p99 can equal the observed maximum and has limited statistical tail resolution.
Retain raw `samples.csv`, per-round `results.json`, preparation JSON, pixel metrics,
PNGs and renderer identity. Run other benchmarks/builds separately.

The GPU timer includes host export/validation/encoding, submission and synchronous
completion. Skia's CPU renderer finishes synchronously. Readback/PNG/CSV formatting
are outside measured regions. Native Skia text uses its own glyph coverage; its
pixel comparisons are secondary reports, whereas the three identical-mask paths
fail if a pixel exceeds2channel levels. Surfaces have no color-space transform.
Whitespace and offscreen placement traversal differ between the supported adapters;
shaped and actual visible glyph counts are recorded separately.

Native AOT uses a separate RID lock profile:

```powershell
dotnet publish tools/TextPerformanceProbe -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json --artifacts-path "$run/aot-build"
dotnet restore tools/TextPerformanceProbe --locked-mode --artifacts-path "$run/build"
```

Run the executable from `aot-build/publish/TextPerformanceProbe/release_win-x64`
with an existing output directory. Check canonical lock hashes and the published
`Assets/Fonts/OFL.txt`. The font remains embedded; do not replace it with a system
font. Windows native visible execution is the qualified target for this campaign.

`ViewportForge.TextPerformanceTests` exercises CPU options, workload bounds,
percentile math, allocation controls and differential-image counting; native tests
remain separately categorized. `text-performance-stryker-config.json` mutates these
pure contracts, not native application initialization. Rebuild normal assemblies
after mutation. Current-thread allocation metrics exclude other threads and opaque
native allocations. Requested GPU payload/borrowed Skia cache/process memory are
different scopes. Queue completion is not monitor presentation or input latency.
