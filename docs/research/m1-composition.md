# M1 imported-image composition investigation

Research date: 2026-12-03. Scope: VF-PLAT-001, VF-OWN-001 and ADR-0003.
This is source/API inspection plus a compiled capability logger, not executed GPU composition qualification. No
requirement is closed by this report. No new dependencies or reusable controls
were selected.

## Findings and recommended next experiment

A bounded capability query is feasible using the installed Avalonia 11.3.23 API:
after a control attaches, obtain its actual `ElementComposition.GetElementVisual`
and `Compositor`, await `TryGetCompositionGpuInterop`, and record null/exception,
`IsLost`, `DeviceLuid`, `DeviceUuid`, `SupportedImageHandleTypes`,
`SupportedSemaphoreTypes`, and `GetSynchronizationCapabilities` for every image
type. Bound the wait, report timeout explicitly, and close the test window after
the result. This query requires no imported resources. It establishes capability
advertisement only; it cannot establish import success, adapter matching, copies,
GPU completion or presentation. Using the attached control's compositor avoids
assuming the default compositor is the one that will display the image.

Do this query before implementing a semaphore-pair producer. The pinned Windows
ANGLE implementation advertises D3D11 global shared handles and D3D11 NT texture
handles, keyed-mutex synchronization, **no semaphore types**, and a D3D adapter
LUID. Its `ImportSemaphore` throws. A Windows semaphore trial therefore needs a
different compositor backend with advertised compatible synchronization, or a
revised keyed-mutex experiment. Do not silently equate the two trials.

Most significantly, pinned Avalonia's OpenGL/ANGLE imported-image consumer takes
a **GPU snapshot copy**: `GlSkiaImportedImage.TakeSnapshot` calls
`CopyToNewTexture`, allocates a destination texture, and invokes
`gl.CopyTexSubImage2D`. This can avoid a GPU-to-CPU framebuffer transfer while
still copying the image on the GPU. Shared-handle import does not satisfy a strict
zero-GPU-copy objective on this path. The copy implementation is source evidence;
its actual runtime cost and whether this backend is selected remain unmeasured.

Keep the native-child fallback and capability trial separate. The current child
owns a swapchain and is outside the Avalonia scene's normal overlay/clipping
contract; it is not evidence that imported-image composition works. Retain Skia
as the usable baseline while qualifying the producer bridge.

## Producer bridge blockers

The installed WebGPUSharp 0.5.8 nuspec identifies source commit
`92efeb053e7d6e73bb65bfc81e4c75acfdab6766`. Inspection of that exact tree finds
Dawn extension numeric tags in `SType` (including RequestAdapterOptionsLUID,
AdapterPropertiesD3D, SharedTextureMemoryDXGISharedHandleDescriptor and shared
fence tags), but no generated shared-memory/shared-fence descriptor source files.
`gen/WebGPU_FFI.cs` and `gen/DeviceHandle.cs` each contain zero occurrences of
`SharedTextureMemory` or `SharedFence`. `FeatureName` does not expose the required
shared-memory/fence feature constants. An enum tag alone is not an implementation.

The standard adapter info includes vendor/device IDs and backend/type, but no
LUID. Vendor/device equality is insufficient to identify one physical adapter.
The FFI request descriptor supports an extension chain, so an independently
qualified Dawn-specific bridge could provide LUID selection and adapter property
queries. Before writing that bridge, establish the exact shipped native Dawn
revision/header, structure layouts, calling conventions, available exports and
feature support. Do not copy current Dawn layouts against an unidentified binary.
The packaged native DLL was not executed for this investigation.

A complete Windows experiment needs an explicitly owned D3D texture created on
the matching adapter, suitable sharing flags/format, a qualified Dawn shared-memory
import, and the consumer's advertised synchronization. Render into that shared
texture, end producer access before consumer access, await the surface update's
documented completion before reuse/destruction, and release all imported and
native references in reverse acquisition order. Use a bounded number of images,
generation invalidation on resize/loss, and no resource reuse after timeout without
established completion. Record alpha, color space, origin, format and dimensions.
This is proposed work, not executed behavior.

## Primary-source evidence

The following pinned upstream files were fetched read-only through `gh api
repos/OWNER/REPO/contents/PATH?ref=REF`, decoding the contents response. Package
XML API documentation was also inspected under the existing NuGet cache.

* [Avalonia drawing surface sample, 11.3.23](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/samples/GpuInterop/DrawingSurfaceDemoBase.cs): attached-control compositor and interop query; blob `b076f5b4891aa074d17edefc825cc1825e02f86e`.
* [ANGLE external objects, 11.3.23](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Windows/Avalonia.Win32/OpenGl/Angle/AngleExternalObjectsFeature.cs): handle types, keyed mutex, no semaphores, LUID; blob `4526e0e793c4d5ea4335b20b52f798676539e86b`.
* [Skia OpenGL external objects, 11.3.23](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Skia/Avalonia.Skia/Gpu/OpenGl/GlSkiaExternalObjectsFeature.cs): snapshot allocation and GPU copy.
* [Drawing surface, 11.3.23](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Avalonia.Base/Rendering/Composition/CompositionDrawingSurface.cs): keyed mutex, binary/timeline semaphore updates and documented completion lifetime; blob `6d8562bb4a1172fbcea078aef965a8657b948b4e`.
* [Server drawing surface, 11.3.23](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Avalonia.Base/Rendering/Composition/Server/ServerCompositionDrawingSurface.cs): import completion/context checks and snapshot dispatch.
* [WebGPUSharp pinned SType](https://github.com/EmilSV/WebGPUSharp/blob/92efeb053e7d6e73bb65bfc81e4c75acfdab6766/gen/SType.cs), [FFI](https://github.com/EmilSV/WebGPUSharp/blob/92efeb053e7d6e73bb65bfc81e4c75acfdab6766/gen/WebGPU_FFI.cs), [adapter request](https://github.com/EmilSV/WebGPUSharp/blob/92efeb053e7d6e73bb65bfc81e4c75acfdab6766/gen/RequestAdapterOptionsFFI.cs), and [features](https://github.com/EmilSV/WebGPUSharp/blob/92efeb053e7d6e73bb65bfc81e4c75acfdab6766/gen/FeatureName.cs).

The official live [interop API](https://docs.avaloniaui.net/api/avalonia/rendering/composition/icompositiongpuinterop)
and [compositor API](https://docs.avaloniaui.net/api/avalonia/rendering/composition/compositor)
were searched as corroboration; live docs can differ from the pinned package.

## Shared GUI catalog consultation

The catalog review found no qualified engineering viewport. No catalog source or assets were copied.

## Execution and verification limits

Executed: local package metadata/XML inspection, exact upstream source fetches,
source-tree searches, GUI catalog reads. Added `CompositionCapabilities.WriteAsync`
in a separate source file for invocation after attachment. The logger reports
plain AOT-compatible diagnostic text and bounds the query to five seconds by default, observes late query faults,
and performs no resource imports. `dotnet build experiments/SurfaceProbe/SurfaceProbe.csproj
--no-restore -v minimal` passed with zero warnings/errors, elapsed 1.05 seconds,
SDK 10.0.404. After replacing reflection serialization with plain diagnostic text,
`dotnet test tests/ViewportForge.ExperimentTests/ViewportForge.ExperimentTests.csproj
--no-restore --filter FullyQualifiedName~CompositionCapabilitiesTests -v minimal`
rebuilt successfully and passed five cases, zero failed/skipped, 353 ms. Cases:
null visual, negative/zero/over-limit timeout, and unattached visual without GPU.
Logger source SHA256 for those five tests:
`596C9D5446487B1D8BCE2BE8EE700FFC828A31F477716B343DBD4327A53F777F`.
Not executed by this research contribution: capability query,
shared-texture/fence import, adapter matching, window composition, physical GPU,
Linux, DPI/input, resize/fault campaigns, performance/copy measurement. This is a
research contribution. Code coverage, mutation, fuzz and
property results were not measured for the logger in this isolated test run; historical coverage does not
cover it. Runtime import implementation and VF-PLAT-001 remain open.

## Acceptance ledger: keep the original gates distinct

The repository's `initial-design.md` defines bounded M1 acceptance separately
from full platform/interop acceptance. `execution-plan.md` describes executable
spikes as feasibility observations. Do not retrospectively make every production
qualification objective a prerequisite to reporting a useful Windows trial.

| Original bounded M1 gate | Existing evidence and limit |
|---|---|
| Executable Skia and WebGPU paths | Historical initial-results records both Windows paths; new work must cite its own exact run. Feasible Windows trial, not production qualification. |
| Equivalent geometry | Historical workload/raster comparison exists; irregular persistent upload is a deeper workload goal. |
| Adapter reporting | Standard WebGPU adapter reporting exists. Compositor identity capability logger is compiled; matching identities/import are separate unverified gates. |
| Explicit cleanup | Raw offscreen ownership evidence exists; full sharing/presentation ownership still needs its own test. |
| Resize/DPI/input demonstration | Historical resize smoke exists at scale 1. Historical report explicitly says manual input and DPI transition verification were not completed. These original bounded gates remain incomplete until new evidence. |
| Allocation and submission/completion semantics recorded | Historical evidence distinguishes timings; never treat submission timing or FPS as input-to-display latency. |
| AOT built and run | Historical Windows AOT execution exists; capability logger needs renewed AOT execution if included in that claim. |

Full VF-PLAT-001 additionally names Windows **and Linux** integration, including
native composition. Linux desktop composition and input/DPI are not established by
Windows results or Linux offscreen software Vulkan. macOS explicitly follows.
The remaining platform gates must stay visible even when the Windows trial is
reported feasible.

Deeper qualification goals in ADR-0003/roadmap include external handle import,
matching adapters, synchronization ownership, GPU copy accounting, loss/fault
recovery, repeated lifecycle testing, Dawn/wgpu-native comparison, representative
persistent irregular workloads, and measured input-to-display under contention.
These are valid next work, but do not erase the bounded prototype's actual
evidence or silently redefine its original acceptance. Persistent instance buffers
were explicitly assigned to M2 in `initial-design.md`; the roadmap's later M1
expansion should be treated as an additional qualification goal until reconciled.

## Bounded X11 adapter trial

`X11Window.cs` is an experimental Linux x64/LP64 Xlib owner. It opens its own
display connection, creates/maps a window (optionally under an existing parent
XID), drains a bounded event burst, observes ConfigureNotify dimensions, dispatches
button 4/5 wheel directions, and implements WM_PROTOCOLS/WM_DELETE_WINDOW.
WM_DELETE stops rendering while keeping the window alive so GPU borrowers can be
released before disposing the owner. Observed DestroyNotify clears the XID.
Disposal is idempotent. Single-thread use is required; this is not a generic
thread-safe or fault-isolated X11 toolkit. Xlib errors caused by arbitrary
external destruction/races are not a verified recoverable boundary.

Runtime dependency: system `libX11.so.6`; tested Ubuntu-24.04 package
`libx11-6:amd64` version `2:1.8.7-1ubuntu0.1`, existing WSL DISPLAY `:0` with
WAYLAND_DISPLAY `wayland-0`. This tests an X11 connection in WSLg, not native
Wayland surface support, a physical Linux desktop, or physical GPU presentation.
Xvfb is installed but was not used for this standalone adapter run.

`/usr/include/X11/Xlib.h` was absent. Without installing/changing system packages,
`apt download libx11-dev x11proto-dev` and `dpkg-deb -x` extracted distribution
headers under `/tmp/viewportforge-x11-headers`. A C `sizeof/offsetof` program was
compiled using `cc -I/tmp/viewportforge-x11-headers/usr/include -x c ...` against
the actual Xlib header. It reported XEvent size 192; client window offset 32,
message type 40, format 48, data 56; button 84; configure width 56, height 60;
destroy window 40. The C# explicit union uses these LP64 offsets and rejects
other operating systems/process architectures. This is checked ABI evidence,
not an inferred layout from another platform's C declarations.

The system library is used dynamically and no X11 library/header files are
redistributed by this change. The extracted package copyright identifies the
X.Org standard permissive license and legacy per-file notices; shipping a copy
of libX11 later requires preserving the actual distribution's complete copyright
file and transitive native dependency notices. Header declarations were consulted
for interoperability; no implementation or assets were copied into this project.

Non-GPU smoke used a temporary net10.0 console project under
`/tmp/viewportforge-x11-smoke`, copying only X11Window.cs and calling its public
experiment operations. `dotnet run --project trial.csproj` exited zero and printed
`resizeAndWheelObserved=True wheel=[1,-1] disposedDisplay=0 disposedHandle=0
pumpAfterDispose=False`. It created 320x240, requested 640x480, observed the size
and XSendEvent wheel pair within a three-second deadline, rejected direction 0,
and disposed twice. No native GPU or compositor import ran in this isolated trial.
Windows project build also passed zero warnings/errors (1.09 seconds).
X11Window.cs SHA256 for this trial:
`3C7D85687496DAFF2A47636D6599A9CC86FC47440FE810DBB0D36CA99A8BDE2C`.
WM_DELETE and hostile external destruction, Linux coverage, mutation/fuzz and
property testing remain unmeasured by this smoke. The parent campaign must
record its own final integrated source hashes and presentation evidence.

### X11 child visual correction

The parent campaign subsequently observed standalone Vulkan presentation passing
while the Avalonia child failed with Dawn's opaque-alpha requirement. The initial
XCreateSimpleWindow inherited its parent's visual/depth; an ARGB Avalonia parent
can therefore force a depth-32 child surface whose advertised alpha modes do not
include the opaque mode required by this Dawn Vulkan path. This is a diagnosed
compatibility constraint, not evidence that premultiplied alpha is implemented.

The owner now uses XCreateWindow with the screen's explicit default visual/depth,
an owned colormap and CWBorderPixel | CWColormap. A compiled header ABI probe
reported XSetWindowAttributes size 112, border_pixel offset 24, colormap offset
96. The tested screen default is depth 24. A separate C/Xlib compatibility probe
created a depth-32 TrueColor parent and a depth-24 child using those same explicit
attributes, mapped/synchronized both, and queried child geometry. It exited zero:
`parentDepth=32 childDepth=24 geometryOK=1 size=320x240`.

The updated C# non-GPU smoke again passed resize/wheel/idempotent disposal and
reported `defaultDepth=24 explicitVisual=True`; Windows build passed zero
warnings/errors (1.28 seconds). X11Window.cs SHA256 for this correction:
`8B6ED2C16F6F726D87DCBED86457B5C0758F1B4F2FA20857B882842AA7395C15`.
This supports mixed-depth X11 window creation on the tested server. It does not
by itself verify the integrated Avalonia child GPU swapchain; that result belongs
to the parent campaign after rebuilding the corrected source. The producer must
still negotiate supported opaque alpha and reject unsupported configurations.

### Avalonia X11 scaling source and bounded interpretation

Pinned [X11Screens.Scaling.cs](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Avalonia.X11/Screens/X11Screens.Scaling.cs),
blob `3398580750b1e5405907cf804480a2e45726ad7b`, reads
AVALONIA_GLOBAL_SCALE_FACTOR and AVALONIA_SCREEN_SCALE_FACTORS using invariant
numeric parsing. The global factor normally multiplies the X resource DPI-derived
base. Setting the screen factor configuration to `1` selects the configured
provider with a base of one; the global factor then produces exactly 1.5 or 2
without changing OS/X resource DPI. This is Avalonia's actual platform scaling
path, not assigning a fake RenderScaling value in application code.

From a checked Linux directory containing the built executable and native assets:

```sh
test -d /path/to/linux-build && cd /path/to/linux-build
env AVALONIA_SCREEN_SCALE_FACTORS=1 AVALONIA_GLOBAL_SCALE_FACTOR=1.5 dotnet SurfaceProbe.dll avalonia-gpu 1280 720 16384 120 --smoke --uploaded
env AVALONIA_SCREEN_SCALE_FACTORS=1 AVALONIA_GLOBAL_SCALE_FACTOR=2 dotnet SurfaceProbe.dll avalonia-gpu 1280 720 16384 120 --smoke --uploaded
```

Replace the placeholder with the campaign's actual output directory and record
its exact path/command. The numeric `120` is required before flags by the current
positional parser, even though Avalonia smoke duration comes from its timer.
Use avalonia-skia to exercise the fallback at the same scales. Confirm actual
render-scaling in output and pixel-size consequences. These are process-start
nonunit-scale trials, not live monitor-to-monitor DPI transitions, actual display
DPI changes or physical input-to-display measurements. This research establishes
source support and exact commands; execution belongs to the parent campaign.

### Independent source review of X11 integration

Review scope: current X11Window, RawGpuProbe Xlib surface creation/capability/
acquisition/release changes, and ProbeApp child host integration. No new GPU run
was performed for this review. The XEvent and XSetWindowAttributes field layouts
match the executed LP64 header probes. The normal path keeps the X display/window
owner alive through raw surface disposal, and the host releases rendering before
destroying the child. WM_DELETE retains the XID for orderly borrower release;
DestroyNotify prevents subsequent owner operations on an observed dead XID.

Remaining findings: disposal currently drains events until empty, unlike Pump's
bounded burst, so hostile event flood could delay disposal indefinitely. A bounded
snapshot of pending events or an explicit bounded cleanup policy is preferable
before claiming robust shutdown. Default-screen visual/root selection assumes the
parent belongs to that screen; the tested WSLg setup supports that assumption,
but arbitrary multi-screen parents are not qualified. Xlib's asynchronous error
handling and races with unrelated external destruction remain outside recovery
coverage. Program help's Windows-only presentation wording is stale after adding
the X11 path. These findings do not invalidate the bounded successful trial;
they constrain production/general-platform claims and require disposition.
