# Analog data qualification probe

CPU-only immutable source/index qualification, separate from rendering and display.
The generator writes 65,536-double blocks; it never allocates a 100M-sample array.
The file is exact little-endian float64. Known spikes are +1e6 at Count/3 and -1e6
at Count/2. NaN marks sample0,65535,last and multiples of1,000,003, except spikes.
An independent sequential file scan checks the full summary and all4096 bins;
additional direct file reads check boundary/spike intervals against both indexes.

Run from the checkout root, with an existing run directory stored in `.run-path`:

```powershell
$run = Get-Content -LiteralPath '.run-path'
if (-not (Test-Path -LiteralPath $run -PathType Container)) { throw 'Missing artifact run' }
$probeOutput = Join-Path $run 'data-large'
if (-not (Test-Path -LiteralPath $probeOutput -PathType Container)) {
    New-Item -ItemType Directory -Path $probeOutput | Out-Null
}
dotnet run --project tools/AnalogDataProbe -c Release -- $probeOutput 100000000 1000
```

`--reuse` requires the same fixture file, then repeats independent scanning and
checks. Results distinguish generation, oracle scan, map/validation and both index
builds. Query p50/p95/p99/worst cover4096 exact bins over a moving one-eighth-source
window. The assertion-free NoInlining measurement has an escaping allocation
positive control. Index scalar/SIMD construction differs; query execution is shared.
WorkingSet64 measures the entire process, not native allocation/residency ownership.

For Native AOT, use separate RID lock paths in both this project and referenced
projects. Preserve and compare canonical lock hashes, then restore normally:

```powershell
foreach ($projectDirectory in @('tools/AnalogDataProbe','src/ViewportForge.Data')) {
    if (-not (Test-Path -LiteralPath $projectDirectory -PathType Container)) { throw 'Missing project' }
    $lockDirectory = Join-Path $projectDirectory 'locks'
    if (-not (Test-Path -LiteralPath $lockDirectory -PathType Container)) {
        New-Item -ItemType Directory -Path $lockDirectory | Out-Null
    }
}
if (-not (Test-Path -LiteralPath $probeOutput -PathType Container)) { throw 'Missing artifact directory' }
$aotOutput = Join-Path $probeOutput 'aot'
if (-not (Test-Path -LiteralPath $aotOutput -PathType Container)) {
    New-Item -ItemType Directory -Path $aotOutput | Out-Null
}
dotnet publish tools/AnalogDataProbe -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json -o $aotOutput
dotnet restore tools/AnalogDataProbe --locked-mode
dotnet restore src/ViewportForge.Data --locked-mode
& (Join-Path $aotOutput 'AnalogDataProbe.exe') $probeOutput 100000000 1000 --reuse
```

Portable Native AOT and JIT can choose different Vector<double> lane counts; the
report records the observed count rather than assuming an ISA or a speedup.
The probe's own branches are not part of Data library Coverlet qualification.
