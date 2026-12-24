# Native analog viewer

Build from the repository root with the pinned .NET SDK. The visible desktop sample
supports Skia by default and the Windows native WebGPU host with `--gpu`.

```powershell
$repo = Get-Location
if (!(Test-Path -LiteralPath $repo -PathType Container)) { throw 'Missing checkout' }
dotnet run --project samples/WaveformViewer/WaveformViewer.csproj -- --smoke
# Bounded block acquisition: each acknowledged append publishes one immutable snapshot.
dotnet run --project samples/WaveformViewer/WaveformViewer.csproj -- --gpu --stream --samples 1000000
```

Synthetic defaults are 1,000,000 samples, spacing `1e-9` seconds, and a time origin
of `1e12` seconds. One isolated 25 V spike and NaN gaps challenge overview reductions.
The origin and offsets remain separate doubles; labels use G17 precision.

Mapped files contain values only: exact little-endian float64 samples, with NaN
meaning unknown and infinity rejected. The file carries **no time metadata**.
Supply `--interval` and `--origin` to interpret its samples. Omitting those options
explicitly uses the synthetic defaults above; no time metadata is inferred.
For the 100M qualification fixture, spacing is `1e-6` seconds and origin is `1e12`:

```powershell
$repo = Get-Location
if (!(Test-Path -LiteralPath $repo -PathType Container)) { throw 'Missing checkout' }
$artifactRoot = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (!(Test-Path -LiteralPath $artifactRoot -PathType Container)) { throw 'Missing artifact root' }
# Replace this with the actual existing qualification run's fixture path.
$rawFile = Join-Path $artifactRoot 'ViewportForge\windows-x64\RUN\data-large\analog-v1-100000000.f64'
if (!(Test-Path -LiteralPath $rawFile -PathType Leaf)) { throw 'Missing mapped fixture' }
dotnet run --project samples/WaveformViewer/WaveformViewer.csproj -- --gpu --mapped $rawFile --interval 0.000001 --origin 1000000000000
```

`--smoke` checks loaded sample count, the synthetic spike, pan/time zoom, cursor,
history, fit/follow, actual resize and renderer progress, then closes. GPU progress
names render completion and presentation queue completion; neither is monitor timing.
`--mcp` uses stdout exclusively for bounded MCP protocol traffic. Thirteen
`waveform.*` tools share the UI command parser; structured state includes selected
time offsets and explicit null unknown sample values. Reset fits and resumes follow;
pan/zoom suspend follow. A real SDK process probe is available:

```powershell
$repo = Get-Location
if (!(Test-Path -LiteralPath $repo -PathType Container)) { throw 'Missing checkout' }
dotnet build tools/GalleryAutomationProbe/GalleryAutomationProbe.csproj
dotnet build samples/WaveformViewer/WaveformViewer.csproj
dotnet run --project tools/GalleryAutomationProbe/GalleryAutomationProbe.csproj --no-build -- samples/WaveformViewer/bin/Debug/net10.0/WaveformViewer.exe --waveform --gpu --stream
```

Controllers and source replacement stay on the owner dispatcher. Immutable mapped
or copied sources/indexes are built on a worker. Stream admission reserves a bounded
copy before ownership transfer; the sample awaits commit and one UI publication
before producing the next block. Closing cancels workers, retires unclaimed
publications and observes their completion without blocking the dispatcher.
Existing renderer/font dependencies and the Noto Sans OFL notice are inherited
from ViewportForge.Avalonia; no additional redistributed font or image is introduced.
