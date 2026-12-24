# Provenance and redistribution
One unmodified Noto Sans font fixture and its exact OFL notice are vendored as listed below.
No third-party images, shaders, product assets or source files are vendored.
All experimental C#/WGSL is original integration/workload code written for this project;
upstream API documentation was consulted. NuGet assets are restored, not checked in.

| Dependency | Source | License/provenance action before distribution |
|---|---|---|
| WebGPUSharp 0.5.8 | https://github.com/EmilSV/WebGPUSharp | MIT wrapper; retain license |
| Bundled Dawn runtimes | WebGPUSharp NuGet runtimes; https://dawn.googlesource.com/dawn | BSD-3-Clause; recover native build provenance and all third-party notices |
| Avalonia 11.3.23 | https://github.com/AvaloniaUI/Avalonia | MIT; inspect transitive native dependency notices |
| SkiaSharp 2.88.9 | https://github.com/mono/SkiaSharp | MIT wrapper; Skia BSD and third-party notices |
| SkiaSharp.NativeAssets.Linux 2.88.9 (M2 standalone graph) | https://www.nuget.org/packages/SkiaSharp.NativeAssets.Linux/2.88.9 | Matching previously restored Linux runtime, now an explicit dependency; Skia BSD/third-party notices and system Fontconfig dependencies remain distribution obligations |
| BenchmarkDotNet, xUnit, CsCheck, Coverlet, Stryker | locked NuGet packages / upstream project metadata | Development dependencies; exact licenses in packages must accompany redistributed tooling where required |

packages.lock.json records transitive package versions/content hashes. Runtime binary
hashes are verification provenance, not a substitute for a complete release SBOM.
The repository MIT license does not relicense external dependencies. Packaging remains
open until notice completeness, platform dependencies and runtime build source are audited.
## Verification asset

| Path | Author | Source | License | Conditions |
|---|---|---|---|---|
| docs/verification/images/m1-linux-150.png | ViewportForge trial generated screenshot, 2026-12-03 | Local Linux X11/Avalonia raw WebGPU run; source in this repository | Project MIT; no third-party image asset copied | Verification image only, software Vulkan at150% startup scale; not a redistributed font/native library |
| docs/verification/images/m4-native-waveform.png | Project-generated Windows Native AOT waveform capture, 2026-12-05 | Actual WebGPU hardware streaming viewer; original JPEG retained in local run, decoded/re-encoded as PNG without content edits | Project MIT for generated image; pinned Noto Sans/OFL notice remains separately retained | 1122x712 window capture,1120x559 native viewport,1M samples; pointer halo retained; visual verification only, no golden-pixel or display-latency claim; SHA256488BC6039728C21D4224B3BF3E7B3F304666F2591DB291F044B4730FB81F1420 |

## Decision experiment dependencies

| Dependency | Source | License/provenance |
|---|---|---|
| Vortice.Direct3D11 3.8.3 / Vortice.DXGI | https://github.com/amerkoleci/Vortice.Windows at9e609cb9439c9872aa1b339f177e40ec96f77239 | MIT; restored native-interface bindings, not vendored; inspect transitive SharpGen.Runtime2.4.2-beta notices before distribution |
| Avalonia.Themes.Fluent 11.3.23 | https://github.com/AvaloniaUI/Avalonia | MIT; reused official control templates in the decision demo only |

DawnSharedApi.cs is original narrow integration glue mechanically mapping API declarations
from the exact matched Dawn header/native D3D backend. The BSD-3-Clause native runtime and
header provenance are recorded in dawn-shared-bridge.json; no downloaded header or binary
is committed. Preserve Dawn and transitive third-party notices before distributing native
packages. The project MIT license does not replace those notices.

| Verification asset | Author/source | License/conditions |
|---|---|---|
| docs/verification/images/decision-waveform-linux-150.png | Own generated1M-sample waveform screenshot; Linux X11 software Vulkan/Avalonia at150% startup scale | Project MIT verification image; no third-party image copied or font/native binary redistributed |
| docs/verification/images/frame-preparation-skia-linux-150.png | Own synthetic waveform screenshot; Linux Native AOT Skia/Avalonia at150% startup scale after cursor burst | Project MIT verification image; no third-party image copied or font/native binary redistributed |
| docs/verification/images/m2-gallery.png | Own synthetic primitive workload exported from the Windows physical WebGPU backend | Project MIT verification image; diagnostic offscreen render, no copied third-party assets/fonts |

## M3 adapter and text proof

The existing Avalonia/Themes.Fluent/Skia dependencies also serve InteractiveGallery
and TextProbe. HarfBuzzSharp 8.3.1.1 is an existing restored text dependency (MIT
wrapper; upstream HarfBuzz and native third-party notices remain release obligations).
TextProbe uses installed platform fonts without copying or redistributing font files;
font families, glyph counts and image hashes are machine-dependent. No deterministic
font fixture is vendored or licensed by this change.

| Path | Author | Source | License | Conditions |
|---|---|---|---|---|
| docs/verification/images/m3-slice-linux-150.png | ViewportForge generated verification capture, 2026-12-04 | Local Linux X11/Avalonia Skia gallery, source in this repository | Project MIT for generated screenshot; no third-party image copied | Startup scaling 1.5; software/native baseline, not physical GPU or latency qualification; no font binary redistributed |

## Pinned M3 font fixture (2026-12-05)

| Path | Author | Exact source | License | Conditions / changes |
|---|---|---|---|---|
| src/ViewportForge.Avalonia/Assets/Fonts/NotoSans-Regular.ttf | Copyright 2022 The Noto Project Authors | NotoSans-v2.015 archive, NotoSans/hinted/ttf/NotoSans-Regular.ttf; https://github.com/notofonts/latin-greek-cyrillic/releases/tag/NotoSans-v2.015 | OFL-1.1 | Unmodified font, original names; never sell alone; retain copyright/OFL and font licensing |
| src/ViewportForge.Avalonia/Assets/Fonts/OFL.txt | The Noto Project Authors / SIL | Exact OFL.txt archive member | OFL-1.1 notice | Copied byte-for-byte; embedded and copied to build/publish outputs |

Font SHA256: 478C558EA716033CD60C03438F628DFA75694DCF6B5F6D505A2F05FD2B4F3823.
License SHA256: CEE9892F9F0CC8FE882C9E9537EE6A89621D86EE7CEAF70B02E2B2B1C25C061A.
The annotated tag object is 0aabc14885f9edaf467f05a2499a1a00c09f0b56;
its dereferenced source commit is c4a321e123e4d4ff315f57f4e0adf294fe3a95be.
Exact archive URL/member/archive hash and modification declaration are retained in
Assets/Fonts/provenance.json. The 117 MB release archive remains a bulk artifact,
not a Git asset. The font remains OFL; the project MIT license does not relicense it.

The historical TextProbe still uses installed fonts for its old fallback experiments;
the reusable M3 cache uses this exact embedded face and explicitly rejects missing
or fallback glyphs. Pinning bytes does not imply universal Unicode or cross-platform
pixel equality. Native host/driver dependencies and notices remain separate release
obligations; checking the font notice alone is not a complete release SBOM.
| Verification image | Author/source | License and limits |
|---|---|---|
| docs/verification/images/m3-glyph-linux-150.png | Project-generated Linux X11/Avalonia Skia capture, 2026-12-05 | Project MIT for generated image; pinned Noto Sans is OFL, original notice retained separately; 150% startup scaling, no physical-GPU or latency qualification |
