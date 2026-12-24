# CompositionProbe (Windows feasibility diagnostic)

This independent executable imports one shared D3D11 BGRA8 texture into the attached
Avalonia 11.3.23 compositor. Its default producer is **D3D11**; `--webgpu` selects the exact-Dawn bridge in SurfaceProbe.
The adapter is selected by the compositor's exact eight-byte LUID. GPU clears create
three colored regions; Avalonia supplies an overlay and clips the viewport inside
an inset border. No framebuffer readback API is used. The pinned ANGLE consumer
performs a GPU snapshot copy; consumer-update completion is not presentation latency.

Run from a checked repository root:

```powershell
if (!(Test-Path -LiteralPath experiments/CompositionProbe -PathType Container)) { throw 'Missing probe' }
dotnet run --project experiments/CompositionProbe/CompositionProbe.csproj -- --smoke
```

Smoke changes the window size twice and closes. Without `--smoke`, close the window
normally. Producer acquire key 0 has a two-second timeout, producer releases key 1,
consumer acquires 1/releases 0. Every consumer update is awaited before reuse,
resize retirement or shutdown. Import disposal is asynchronous: synchronously
blocking it on Avalonia's UI thread deadlocked the initial trial. Resources remain
alive while a consumer update is outstanding; a hung consumer can therefore delay
shutdown. Device-loss, hostile external destruction, compositor-stall recovery and
arbitrary detach/reattach are not qualified. This single-use control is not a
production viewport. There are no staging textures or CPU texture mappings.

## Reuse decision and provenance

Vortice.Direct3D11 3.8.3 was selected after querying current official NuGet package
versions and upstream source. Existing Avalonia's D3D sample uses obsolete SharpDX;
Vortice provides maintained typed D3D11/DXGI ownership and supports net10.0.
Silk.NET remains an alternative but would require more low-level COM glue for this
bounded trial. No additional renderer abstraction was introduced.

* [Vortice source](https://github.com/amerkoleci/Vortice.Windows), package source commit
  `9e609cb9439c9872aa1b339f177e40ec96f77239`, MIT, Amer Koleci and contributors.
* [D3D11 sharing flags](https://learn.microsoft.com/en-us/windows/win32/api/d3d11/ne-d3d11-d3d11_resource_misc_flag)
  and [keyed mutex](https://learn.microsoft.com/en-us/windows/win32/api/dxgi/nf-dxgi-idxgikeyedmutex-acquiresync)
  define resource and synchronization contracts. AcquireSync's positive WAIT_TIMEOUT
  must be handled explicitly. Vortice's generated method returns void, so a narrow
  COM slot-8 call preserves HRESULT; all other COM operations use the library.
* [Pinned Avalonia sample](https://github.com/AvaloniaUI/Avalonia/tree/11.3.23/samples/GpuInterop/D3DDemo)
  and [drawing-surface contract](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Avalonia.Base/Rendering/Composition/CompositionDrawingSurface.cs)
  informed the import protocol. No sample implementation/assets were copied.
* Transitive SharpGen.Runtime 2.4.2-beta emits IL2104 trim warnings during AOT;
  successful smoke execution does not qualify every generated COM operation.
* D3D11/DXGI are system Windows components, not redistributed native DLLs.
  Avalonia, Skia and Vortice package licenses/notices must accompany any distribution;
  this experimental build is local and not a distribution package.

## Executed evidence (2026-12-03)

SDK 10.0.404; Windows Intel UHD Graphics 630; compositor LUID `0000000000012B3C`.
`dotnet build experiments/CompositionProbe/CompositionProbe.csproj --no-restore -v minimal`
passed with zero warnings/errors after correction. Patterned debug smoke exited 0,
119 awaited updates and three generations: 740x500, 910x590, 640x590, scaling 1.
First consumer-update completion was 128.057 ms, a cold observation, not a benchmark.
An earlier unpatterned AOT publish/run completed with 118 updates/three generations;
one SharpGen.Runtime IL2104 warning. Outputs were local under
`E:/Artifacts/ViewportForge/composition-20261203-bridge/aot`.

No automated pixel oracle, visual screenshot inspection, code coverage, property,
fuzz or mutation campaign ran for this hardware-only probe. Counts measure completed
API operations, not verified display frames. Wrong-key timeout return handling was deliberately exercised on fresh mutexes. Linux and physical DPI/input
transitions remain untested. No requirements are closed solely by this diagnostic.

## Integrated WebGPU mode

The source now wires `--webgpu` to `ViewportForge.Experiments.DawnSharedTextureRenderer`
in the referenced SurfaceProbe project. The integrated debug build and hardware smoke were executed successfully. It switches
to a D3D11 NT shared handle, invokes Dawn's producer, then uses consumer mutex key
0/0. The D3D11-only mode retains global shared handles and keys 1/0. Both paths own
one image and retire imports before closing NT handles. Do not describe the earlier
D3D11 smoke as WebGPU evidence.

A subsequent patterned AOT run passed 120 updates, three generations and exit 0;
first consumer completion 6.578 ms (warm system, incomparable cold observation).
That source predates the pending WebGPU wiring and wrong-key negative check.
The negative check was subsequently executed in debug: all three fresh resources
returned WAIT_TIMEOUT (258) for nonblocking acquire key 99; 117 subsequent normal
updates passed, showing failed acquisition did not steal mutex ownership.
Source hash for the patterned AOT before those additions:
`1AC0B1487D9DAC210680D5F64C4E10E32A7B4542973F224FFDD5F3376AB34DB1`.

Integrated WebGPU command: `dotnet run --project experiments/CompositionProbe/CompositionProbe.csproj --no-build -- --webgpu --smoke`. Build passed zero warnings/errors. Hardware smoke exited zero: 95 updates, three generations, adapter Intel UHD630/D3D11 driver31.0.101.2141, compositor LUID12B3C. First consumer completion129.734ms (cold, not presentation). Dawn producer Begin/EndAccess uses internal keyed-mutex key0; the consumer uses0/0 only after producer rendering and completion. This run is actual WebGPU-to-Avalonia import evidence and remains a bounded experimental result.


Integrated AOT publish command:
`dotnet publish experiments/CompositionProbe/CompositionProbe.csproj -r win-x64 -c Release -p:PublishAot=true -o E:/Artifacts/ViewportForge/composition-20261203-bridge/aot-webgpu -v minimal`.
One SharpGen IL2104 warning; publish completed. Running the resulting executable
with `--webgpu --smoke` exited zero, 116 consumer updates/three generations,
three wrong-key negative checks; first completion 13.968 ms (warm observation).
Source hashes for that actual run:

* CompositionProbe/Program.cs: `4C7B50254247468015CF2EA8FD9F688D9C20E79BE8A8E2E9A84C5C26CAC01B77`
* SurfaceProbe/DawnSharedApi.cs: `06D66FB0FE0EC52B0974B180BFC4CDF061C0FA4C40DFCBED0F53A8BCC4060CB6`
* SurfaceProbe/RawGpuProbe.cs: `19123603781A0E055CD8470A72C79719220A7578F5E4991D2555DEB5CC1EF683`

These hashes do not cover later parent edits. No current-source coverage or mutation
measurement was produced by these executable smokes.

## Instrumented functional smoke and negative adapter test

After adding bounded telemetry, current debug build again passed zero warnings/errors.
`dotnet run --project experiments/CompositionProbe/CompositionProbe.csproj --no-build -- --webgpu --smoke`
exited zero with 99 updates and three resize generations. A deliberately bogus
LUID (real LUID XOR 0x1000000000000000) failed native EnumAdapterByLuid with
0x887A0002 and raised InvalidOperationException (adapter request status 3).
The normal renderer then succeeded, showing the failed selection did not prevent
subsequent resource use. All three wrong-key mutex checks passed. Shutdown invokes
Stop twice and final imported-image disposal twice; cached completion tasks make
these repeated sequential calls idempotent. Control attachment remains single-use.

Each stage keeps the first 256 samples, includes startup, uses nearest-rank
percentiles, and reports milliseconds. This short functional run measured:

| Stage | n | p50 | p95 | p99 | worst |
|---|---:|---:|---:|---:|---:|
| WebGPU producer queue completion plus EndAccess | 99 | 0.998 | 6.843 | 18.133 | 18.133 |
| Awaited consumer snapshot update including UI scheduling | 99 | 9.849 | 16.441 | 141.863 | 141.863 |

D3D11-only producer telemetry names submission rather than GPU completion.
These are smoke observations, not controlled benchmarks or presentation latency;
no allocation claims follow from them. Producer telemetry excludes resize allocation
and failed-adapter setup. Program.cs SHA256: `527166402AA31601A0043053C44EFA23E7785D319B7BEC2B04786B84CC3AD462`.
This latest instrumentation/negative-test revision has not yet been republished AOT.

## Current handoff

Use ../../docs/verification/decision-reproduction.md for current commands and
../../docs/verification/decision-results.md for the integrated verdict. Earlier command
blocks/source hashes above are historical execution evidence, not a promise that they
use the current RID-lock policy. Initial AOT publishes changed canonical lock files;
normal locks were repaired and separate RID/AOT locks now preserve reproducible normal
restores. Never repeat a historical publish command without its current lock override.
