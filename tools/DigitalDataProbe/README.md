# Digital mapped qualification

`DigitalDataProbe <existing-output-directory> [count=1000000] [iterations=240] [--reuse]`
uses a canonical width-eight little-endian fixture, with one transition per exact tick
starting at `long.MinValue`. Each 32-byte record is tick, ones, unknown and high-impedance
masks. Every 31st event is full X, otherwise every 37th is full Z, otherwise ones is
`index & 255`. LastTick is the final event tick. No full-size event array is allocated.

Generation refuses to overwrite files. Reuse scans and validates every fixture record
against the known formula; its oracle decodes file bytes independently of source/index
methods and compares full, 4096 exact integer-time bins and narrow boundary/pulse windows.
The query benchmark prepares 4096 bins over a panning one-eighth extent. It is CPU-only;
geometry, GPU completion, presentation and input latency are outside its scope.

Resolve `CODEX_ARTIFACT_ROOT` or the existing `E:/Artifacts`, verify directories and use
a unique run directory. For example, from the repository root:

```powershell
$root = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:/Artifacts' }
if (!(Test-Path -LiteralPath $root -PathType Container)) { throw 'Missing artifact root' }
$run = Join-Path $root ('ViewportForge-digital-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
if (!(Test-Path -LiteralPath $run -PathType Container)) { New-Item -ItemType Directory -Path $run | Out-Null }
dotnet build tools/DigitalDataProbe/DigitalDataProbe.csproj -c Release --artifacts-path "$run/managed"
dotnet "$run/managed/bin/DigitalDataProbe/release/DigitalDataProbe.dll" $run 100000000 240
dotnet publish tools/DigitalDataProbe/DigitalDataProbe.csproj -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json --artifacts-path "$run/aot"
& "$run/aot/publish/DigitalDataProbe/release_win-x64/DigitalDataProbe.exe" $run 100000000 240 --reuse
dotnet restore tools/DigitalDataProbe/DigitalDataProbe.csproj --locked-mode
```

The AOT lock property applies to referenced projects as well. Preserve normal locks.
JSON serialization uses a source-generated context. Exact ticks are strings.
Reports include payloads, process working/private memory and managed heap bytes;
these do not measure native allocation totals. Query allocation is current-thread only,
checked with a non-inlined measurement helper and an escaping positive control.
