# Initial traceability — all requirements remain Draft

## Local text qualification trace (2026-12-07)

The historical heading applies to the initial baseline. text-performance.sdoc
statuses close the bounded local measurement requirements, not the broad120Hz or
input-to-display objective. See verification/text-performance-results.md.

| Requirement | Implementation | Verification evidence |
|---|---|---|
| VF-TEXT-PERF-EQUIV-001 | TextPerformanceProbe, SkiaTextFrame, NativeTextFrame, WebGpuBackend |144pixel comparisons, renderer identity, pinned font/provenance |
| VF-TEXT-PERF-TIMING-001 | Runner, RealTextBenchmarks, TextPerformanceSummary |540round series/109757frames, pooled summary, independent CSV/JSON validation |
| VF-TEXT-PERF-LIFETIME-001 | Program preview gate, existing glyph/backend resource owners |470test suite, GlyphGpuTests, NativeAOT preview and native close-during-run |
| VF-TEXT-PERF-EVIDENCE-001 | CPU contract tests, summary/window helpers, evidence manifest | coverage/mutation/property/negative evidence, hashes and reproduction |

## M5 implemented trace (2026-12-06)

M5 statuses are maintained in m5.sdoc; the historical heading applies to the initial
baseline. Bounded acceptance and limitations are recorded in verification/m5-results.md.

| Requirement | Implementation | Verification evidence |
|---|---|---|
| VF-M5-STORAGE-001 | Data/DigitalSources.cs, DigitalMappedSource.cs | DigitalTests, DigitalMappedTests, DigitalMappedBoundaryTests; m5-data-results.md |
| VF-M5-LOD-001 | Data/DigitalEnvelopeIndex.cs | DigitalPropertyTests, DigitalIndependentTests, DigitalMutationTests; m5-data-results.md |
| VF-M5-VIEW-001 | Waveforms/DigitalWaveformController.cs | DigitalControllerTests, DigitalIndependentTests, DigitalBoundaryTests; m5-controller-results.md |
| VF-M5-DEMO-001 | DigitalTimingViewer, DigitalCommandJson, GalleryAutomationProbe/DigitalProbe.cs | m5-integration-review.md; native AOT and13-tool probes |
| VF-M5-LARGE-001 | DigitalDataProbe, DigitalDataBenchmarks | m5-large-data-results.md and m5-large-data-evidence.json |

This is a manually maintained trace index alongside real parsed StrictDoc; automatic
source-link extraction is not yet configured. Passing a spike does not close the broad
production requirement.

| ID | Implementation/design | Verification and status |
|---|---|---|
| VF-SCOPE-001 | experiments/SurfaceProbe; ADR-0001/0002 | Skia/WebGPU equivalent rectangle trials executed; broader comparison incomplete |
| VF-OWN-001 | GpuProbe; ADR-0002 | Managed wrapper API fails deterministic ownership; no closure |
| VF-PREC-001 | initial-design.md | No production camera or precision checks yet |
| VF-TEST-001 | RasterTests, gpu-check; named CI jobs | CPU reference and physical GPU check executed locally; CI not dispatched |
| VF-PERF-001 | Program.Measure; BenchmarkDotNet | Surface microbenchmark only; large-data/latency/allocation objectives open |
| VF-WORK-001 | Workload.At/Validate; SkiaWorkload; WGSL | 16 xUnit tests including CsCheck; integer raster oracle; workload-only mutation |
| VF-PLAT-001 | NativeWindow, ProbeApp, manifest | Windows standalone and child resize smoke; Linux/macOS and composition open |
| VF-AOT-001 | SurfaceProbe publish | Windows x64 native executable run; Linux AOT tracked in verification evidence; release packaging open |
| VF-DATA-001 | roadmap M4/M5 | Not implemented |
| VF-ANALOG-001 | roadmap M4 | Not implemented |
| VF-DIGITAL-001 | roadmap M5 | Not implemented |
| VF-CONCUR-001 | initial-design / roadmap | Not implemented |
| VF-CMD-001 | roadmap M3 | Prototype CLI is not production command/MCP coverage |
| VF-TEXT-001 | Production atlas open; partial TextProbe evidence below | See M3 slice results; no atlas acceptance |
| VF-RAW-001 | RawGpuProbe; raw-check/raw-lifecycle; RawGpuBenchmarks | Offscreen explicit references exercised; presentation/driver memory remain outside scope |
| VF-ASYNC-001 | NativeCompletion; NativeCompletionTests; opt-in NativeGpuTests | Completion/disposal orders and real abandoned adapter/device results; never-delivered callback remains a limitation |

## M1 presentation continuation

| ID | Implementation/design | Verification and remaining scope |
|---|---|---|
| VF-M1-SURFACE-001 | RawGpuProbe, NativeWindow, X11Window, ProbeApp, Program | Windows hardware and Linux software three-path smoke; NativeWindowTests checks reverse callback fault containment; startup scale1/1.5/2 exercised on Linux. Native Wayland, live monitor transitions and forced loss remain open. |
| VF-M1-UPLOAD-001 | IrregularWorkload, RawGpuProbe.UploadInstances, SkiaWorkload | IrregularWorkloadTests, RasterTests and native uploaded test; full reference pixels, target recreation and buffer reuse. No engineering coordinate or large-dataset closure. |
| VF-M1-INTEROP-001 | CompositionCapabilities; m1-composition.md; ADR0003 | Windows actual compositor advertises D3D11 keyed mutex handles/no semaphores; Linux returns unavailable. Shared producer import is unimplemented and no zero-copy claim made. |

VF-OWN-001 now also has explicit raw presentation references; historical managed GpuProbe
remains a finalizer-owned baseline. VF-PLAT-001 has new Linux X11/XWayland software
presentation evidence, not Linux physical-GPU/macOS/native Wayland qualification.
VF-CMD-001 has one shared typed experimental count operation, not a production registry,
CLI/MCP/undo closure. Broader requirements remain Draft.

## Composition and engineering decision slice

| ID | Implementation | Verification / limits |
|---|---|---|
| VF-COMPOSE-001 | DawnSharedApi, RawGpuProbe shared access, CompositionProbe | Matching DLL/header hash, C ABI layout comparison, negative LUID/key checks and real Windows consumer updates/AOT; zero-copy and presentation latency unqualified |
| VF-ENVELOPE-001 | EngineeringModel.UniformWaveform | ModelTests independent scans, boundary sweeps, seeded properties, allocation regression and mutation; scalar uniform immutable data only |
| VF-CAMERA-SLICE-001 | EngineeringModel.Camera1D | ModelTests large-epoch ULP-bounded properties, overflow and command validation; one-dimensional finite campaign, not arbitrary-scale proof |
| VF-INTERACT-SLICE-001 | WaveformDemo, RawGpuProbe.UpdateInstances | WaveformSceneTests, published-Skia-frame pixel regression, malformed GPU update tests and Windows/Linux interactive smoke; production command/MCP/text/spatial selection remain open |

The focused decision experiment supersedes M1's unexecuted bridge status. It does not
retroactively change historical M1 evidence, close all of VF-PREC/VF-CMD/VF-PLAT, or
complete M2/M3. The project remains an experimental architecture evaluation.

## M2 public rendering foundation (current)

The historical statement above describes the earlier slice. The six bounded M2
requirements below now have implemented public libraries and executed acceptance;
broader M3/M7 requirements remain open. See verification/m2-results.md and m2-evidence.json.

| ID | Implementation | Executed verification |
|---|---|---|
| VF-M2-CONTRACT-001 | Core.Primitive/PrimitiveBatch; Rendering.Contracts; three IRenderBackend implementations | ArchitectureTests; CoreTests; common timeout/generation/lifecycle tests; malformed batch atomicity |
| VF-M2-PRECISION-001 | Core.Camera2D/WorldPoint/TimestampDifference | CoreTests; CameraContractTests; fractional/ULP ReviewRegressionTests; seeds in m2-results.md |
| VF-M2-BATCH-001 | WebGpuBackend instance buffer/pipeline/WGSL; Primitive factories | WebGpuTests mixed-shape 2/255 differential; near-limit regressions; actual clipped/full gallery and BDN counters |
| VF-M2-OWNERSHIP-001 | FrameScheduler; WebGPU.NativeCompletion/ErrorState; staged resize and terminal loss handling | FrameSchedulerTests state model/order/cancel/loss; ReviewRegressionTests rollback/map/resize/device isolation and allocation checks; physical GPU/AOT |
| VF-M2-REFERENCE-001 | ReferenceBackend; SkiaBackend baseline | ReferenceTests, AnalyticalCoverageTests, SkiaTests, float32 clip tests; GPU/reference comparisons; actual image export |
| VF-M2-VERIFY-001 | RenderingTests; PrimitiveGallery; FoundationBenchmarks; M2 Stryker configs and CI definitions | Current Windows/Linux/AOT/coverage/mutation/BDN evidence. No CI run, physical Linux/macOS or display qualification claimed |

## First M3 reusable interaction slice (implemented; broader M3 open)

See verification/m3-slice-results.md and ADR0008. These new bounded requirements
remain Draft pending complete M3 integration and acceptance; executed evidence is
recorded without closing the broader VF-TEXT/VF-CMD/platform requirements.

| ID | Implementation | Executed verification and limits |
|---|---|---|
| VF-M3-COMMAND-001 | Interaction.ViewportController/ViewportCommand; adapter Execute | ControllerTests, PropertyTests, GeometryOracleTests; malformed atomicity, bounded history, ownership, seeded independent pan/hit/float campaigns; no full MCP registry |
| VF-M3-GEOMETRY-001 | Controller visibility, grid/axes, original selection-edge strips | Analytic grid/axis/fill/selection fixtures, huge-coordinate regressions, untouched capacity failure, geometry validity; bounded linear rectangle scene only |
| VF-M3-PUBLICATION-001 | Avalonia.ViewportFramePool; one lifetime-fixed control pool | FrameTests retention/saturation/retirement, identity and scaling, producer detach seam; not live compositor endurance qualification |
| VF-M3-HOST-001 | EngineeringViewport; InteractiveGallery; shared SkiaCanvasPainter | Native Windows/Linux smoke, Linux 1.5 startup screenshot, Windows/Linux AOT, raster local-clip/canvas restore; no live monitor, pointer automation or WebGPU presentation qualification |
| VF-TEXT-001 (partial experiment only) | experiments/TextProbe public Avalonia shaping/raster reuse | Seven installed-font fixtures and byte-exact direct-host raster comparison; UTF16 negative/property tests; no production glyph atlas, independent Unicode conformance, deterministic fonts or GPU retirement |

## M3 bounded glyph-cache continuation (2026-12-05)

See ADR0009 and verification/m3-glyph-results.md. Bounded CPU/native evidence is
executed; these requirements remain Draft pending wider M3 integration/acceptance.
The original VF-TEXT-001 remains open for GPU atlas and full text support.

| ID | Implementation | Verification and scope |
|---|---|---|
| VF-M3-GLYPH-CACHE-001 | Text/GlyphAtlas; fixed alpha cells and Dictionary | GlyphTests: 21 cases, two seeded properties, foreign/forged entries, exact capacity, concurrency, copies, disposal and zero warmed thread allocations; Coverlet/Stryker; no GPU residency |
| VF-M3-GLYPH-FRAME-001 | AvaloniaGlyphCache, SkiaTextFrame, EngineeringViewport.SetTextFrame/Operation; gallery | Isolated native TextTests: integer grayscale host comparisons, missing/malformed input, warm cache at saturation, reader/control leases, cross-thread immutable draw and payload retirement; Windows/Linux/AOT smoke and native capture. Actual delayed compositor retirement stress remains open |
| VF-M3-FONT-PROVENANCE-001 | Assets/Fonts TTF/OFL/provenance.json; explicit notice-copy items | Embedded font SHA/OFL checks; exact release-member bytes and tag dereference; Windows/Linux Native AOT published license comparison. No complete native runtime SBOM implied |

## M3 integrated completion (2026-12-05)

This table supersedes the partial M3 dispositions above for the bounded feature set.
The completion report/evidence manifest supplies executed outcomes and unresolved
qualification rather than inferring closure from source or coverage alone.

| ID | Implementation | Acceptance evidence |
|---|---|---|
| VF-M3-COMMAND-001 | ViewportController,13typed actions, bounded inline selection/history | CompletionInteractionTests,CommandAdapterTests,PropertyTests; full selected IDs, box/snap/cursor/atomic failures,0warm command allocations |
| VF-M3-GEOMETRY-001 | double visibility/hits, bounded grid/axes, all selected edges | GeometryOracleTests,CompletionInteractionTests; independent half-open/corner cases and fullscene |
| VF-M3-PUBLICATION-001 | ViewportFramePool three32768slots, immutable compositor leases | FrameTests retention/saturation/disposal; capacity updated for all selected outlines |
| VF-M3-HOST-001 | EngineeringViewport physical input/resize/status/text | nativeWindows/Linux gallery smoke/capture/AOT; rejected resize regression; liveinput/device matrix remains M7 |
| VF-M3-GLYPH-CACHE-001 | GlyphAtlas, immutable GlyphAtlasSnapshot | GlyphTests/SnapshotTests; exact copies/forged metadata/old snapshots/disposal, seeded properties and mutation |
| VF-M3-GLYPH-FRAME-001 | AvaloniaGlyphCache,SkiaTextFrame,TextLabel | native integer host oracle,32labels/4096glyphs,capacity/malformed/offscreen tests and retained native readers |
| VF-M3-FONT-PROVENANCE-001 | pinned TTF/OFL/provenance, publish notices | embedded/source hashes and native/AOT outputs; no complete package SBOM claim |
| VF-M3-GPU-TEXT-001 | WebGpuBackend.Glyphs,ordered DrawRange,GlyphQuad | physicalWindows/softwareLinux GlyphGpuTests; independent seeded pixel blend,append/replacement/fault/loss/resize/zeroalloc; snapshot/quad mutation |
| VF-M3-LABELS-001 | positioned glyph frames, gallery double origin/relative/cursor labels | MultiLabelTests,native clientcapture and gallery smoke |
| VF-M3-AUTOMATION-001 | ViewportCommandJson,optional Automation officialSDK,bounded transport | SDKclient bothprotocols,10hostcases,actualdesktopprocess13tool/negative/EOF probes,sourcegenAOT |
| VF-M3-PRESENT-001 | WebGpuViewportHost,Windowsmanifest,Surfacepartial | SurfacePresentationTests,managed/AOTGPU gallerysmoke; noCPUreadback,queuecompletiononly |

Broader VF-CMD/VF-TEXT/VF-PLAT/VF-PERF remain scoped by the original requirements;
this does not label all Unicode/nativeplatform/displaylatency/endurance work complete.

Acceptance disposition: all eleven VF-M3-* requirements in m3.sdoc/m3-glyphs.sdoc are
Verified against the bounded statements and m3-completion-results/evidence. Final
Windows269pass/0skip and Linux266pass/3explicitWindows-only skips; physicalGPU and
software execution remain separate. Broader original platform/text/performance IDs
retain their existing statuses. No remoteCI execution or production release is implied.

## M4 analog waveform traceability

The bounded statements are in m4.sdoc. Final closure is tied to m4-results.md and
m4-evidence.json; source presence alone does not establish acceptance.

|Requirement|Implementation|Verification evidence|
|---|---|---|
|VF-M4-STORAGE-001|Data Contracts/Sources; immutable copied and mapped payloads|SourceTests, malformed/truncated/infinite mapping cases, disposal/read races; final Data coverage and100M file oracle|
|VF-M4-ENVELOPE-001|AnalogReduction/AnalogEnvelopeIndex;64-sample leaves, SIMD construction and Int128 partitions|Independent scalar/file scans, odd ranges/unknowns/zero/extrema, CsCheck seeded properties, Data mutation,100M4096bins and allocation control|
|VF-M4-STREAM-001|AnalogStream/StreamingSnapshot; reservations, block/sample limits, single-consumer commit|StreamingTests, retained-block budget regression, cancellation/commit/shutdown/concurrent readers, seeded histories, Data coverage/mutation|
|VF-M4-VIEW-001|WaveformController and IViewportFrameSource; double clipping/exact nearest midpoint, cached bounded geometry|ControllerTests/PropertyTests; independent BigInteger dyadic oracle, negative atomicity, spikes/gaps, unknown height, clipping and strict warmed allocation|
|VF-M4-DEMO-001|WaveformViewer, shared Avalonia hosts and WaveformCommandJson/custom MCP overload|Native Skia/GPU/stream/mapped smokes, real SDK process probes, startup negatives, native rendered-revision test, Native AOT and visual evidence|
|VF-M4-COMPUTE-001|ReductionProbe raw compute, integer-key WGSL extrema, scalar/SIMD f32 oracle|86fixtures, partition properties, physicalWindows/softwareLinux opt-in tests, fault/lifetime/negative tests, CPU mutation and transfer-separated percentiles|
|VF-M4-LARGE-001|AnalogDataProbe, real mapped viewer and AnalogViewportProbe|100M independent sequential oracle, payload/build/query measurements,4096bins, current-thread allocation/control, managed/AOT and actual mapped GPU viewer|

Original broad VF-WAVE/VF-PERF/platform requirements retain their existing scope.
Digital four-state events, complete release/hardware/endurance and display-latency
qualification are separate milestones. Finite properties/oracles are not formal proofs.

M4 acceptance: all seven bounded VF-M4 statements are Verified against the final
source/evidence manifest. Windows389pass/0skip, Linux386pass/3namedWindows-only
skips,17/17integrated steps and Windows/Linux Native AOT checks are recorded.
Later copy/index-alias and object-depth test additions were rerun in both full suites;
they did not change production runtime source. General120Hz, physical hardware breadth,
display latency, digital data and release requirements retain their independent gates.

VF-M3-GLYPH-BATCH-001 maps to AvaloniaGlyphCache.TryPrepareLabelBatch and
MultiLabelTests.RunNativeAssertions. On 2026-12-12 with SDK 10.0.404 and
VIEWPORTFORGE_DESKTOP_TESTS=1, dotnet test tests/ViewportForge.TextTests
-c Release -m:3 --collect:"XPlat Code Coverage" passed 3/3 (0 skipped).
Coverlet AvaloniaGlyphCache class 98.05% lines, 82.5% branches. Includes
1024 x four glyphs and rejection of both excess labels and excess text.
No independent batch mutation score or Linux qualification.

VF-M3-PRESENT-001 native child input regression, 2026-12-12. WebGpuViewportHost
uses SS_NOTIFY for STATIC hit testing. With the downstream 1280 x 800
DIP client on Intel UHD 630 Windows, click cpu.address at x=679 in the
window capture after fit. Before the fix the input left A unset and the
clock selected. After the fix A=162 ns, address=0x14, B at center=256 ns,
signed delta=94 ns. Cameo zoom by two retained both. This manual GUI check
does not measure native callback coverage or qualify all DPI/input modes.

VF-TIMING-LANES-01 maps to DigitalLanes.cs, DigitalWaveformController.Prepare,
LaneTests and the existing DigitalControllerTests. Windows SDK 10.0.404
dotnet test tests/ViewportForge.WaveformTests -c Release -m:3 with XPlat
Code Coverage on 2026-12-12 passed 102/102, zero skipped. Waveforms assembly
99.40% lines and 93.01% branches. Includes full-range Int128 rejection,
undo and dense scratch invalidation. No new mutation or GPU claims.
