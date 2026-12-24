# M3 completion qualification — 2026-12-05
**Verdict: bounded M3 complete.** The integrated viewport delivers the original M3
feature set and eleven verified M3 requirements. Final frozen Windows qualification:
**269 passed, 0 failed/skipped; 8/8 runner steps passed; all235captured inputs unchanged**.
Final Linux qualification: **266passed,0failed,3Windows-only skips**, using softwareVulkan,
plus native Skia desktop/MCP checks. Native AOT gallery execution passed on both systems.
Windows GPU gallery explicitly reports hardware=True (Intel integrated,D3D12driver31.0.101.2141).

This is feature/foundation acceptance, not a production release or120Hz/display-latency
qualification. Final4K4096glyph completed-frame p50/p95/p99/worst under concurrentAOTload
were21.8946/46.5897/63.4235/76.5273ms. Whole-app zero allocation, broad platforms/hardware,
full text support, endurance and remaining mutation-oracle hardening remain open.
No push or remote CI dispatch occurred. Exact scopes, hashes and failed attempts are
retained below and in m3-completion-evidence.json.

This report supersedes the earlier partial M3 slice/glyph status for the bounded
interactive viewport. Earlier reports remain historical evidence. Final source hashes,
run outcomes and scope are in m3-completion-evidence.json. M4–M7 are separate milestones;
100M waveforms, million-primitive CAD, broad hardware and release qualification are not
claimed by this work.

## Delivered integration

- UI-independent typed registry: thirteen stable commands for pan, cursor-centered zoom,
  box zoom, single/toggle/box selection, cursor/snapping, reset/history and physical resize.
  Copied4096 rectangles, inline selection bitsets, history32, no silent capacity growth.
- Double world origins and camera-relative visibility/hit testing; half-open paint-order
  hits; complete frame publication with original selected edges and bounded grids/axes.
- Three immutable32768-primitive CPU slots, retained readers and deferred pool retirement.
  The larger slot budget admits4096 selected outlines plus fills/grid/cursor.
- Pinned Avalonia shaping and licensed monochrome Noto masks;32 positioned labels,
  total4096UTF16/glyphs,1024units/label. Numeric full-double origin/relative axes/cursor
  labels use the actual cache in both hosts. Unsupported glyphs return explicit statuses.
- Persistent WebGPU R8 atlas and instanced glyph batches, ordered interleaving, immutable
  CPU snapshots, append-only updates and completion-safe atlas replacement. No eviction
  or color/fallback-font claim. Reference/malformed/resize/loss/allocation checks execute.
- Windows native-child WebGPU presentation with negotiated formats and GPU blit; executable
  Skia fallback on Windows/Linux. GPU blit is a copy, no CPU framebuffer readback in normal
  rendering. Native-child overlay/clipping constraints remain platform constraints.
- Optional official MCP SDK2.4.1 host. Bounded32 requests held through response flush,
  32/64KiB input/output, depth16 and duplicate-property rejection. SDK owns protocol;
  shared typed validation executes on the application owner thread. No network listener.
- Public gallery, reproducible SDK-client process probe and completion-aware timing probe.

## Actual verification

Windows11 10.0.26300.10075, .NETSDK10.0.404/runtime10.0.15, i5-10505,
IntelUHD630 driver31.0.101.2141. The earlier opted-in full Windows run passed254 tests,
0failed/0skipped: Rendering59,Interaction60,Glyph25,Text3,Automation10,
Engineering13,Experiment84. Desktop/native GPU checks ran against actual local APIs;
this is not a mock/headless GPU qualification. Final affected reruns are recorded in
the evidence manifest after review fixes.

The Windows managed GPU gallery smoke completed geometry4/4 and more than130 surface
queue completions; real SDK-client probes of both Skia/GPU discovered13tools, selected
ID0, zoomed to2.5, rejected malformed pan without changing revision, and exited0 on EOF.
The1115x653 native client capture matched reported extents and was visually inspected:
readable origin/relative/cursor labels, grid, blue primitives, gold selection and cursor.
Queue completion is not proof of when the display scanned out the frame.

Initial Windows Native AOT GPU runtime failed because the sample lacked the supported-OS
manifest required by Avalonia child windows. The supportedOS/PerMonitorV2 manifest was
added; final republish/runtime outcomes are recorded below/in evidence. This failure is
not hidden behind the earlier successful managed DLL launch.

Linux runs use a native /tmp source/build tree, WSLUbuntu24.04 X11 and Mesa llvmpipe.
Software Vulkan execution is explicitly not physical Linux GPU qualification. The first
full run failed five new glyph tests because their constructors ignored the existing
software-adapter opt-in; tests now honor the same flag as the rest of the suite. The
backend was correctly rejecting software when hardware was required. Final Linux
results and Native AOT/visual/MCP outcomes are recorded in the evidence manifest.

## Coverage and randomized/mutation scope

Coverlet6.0.4, executed scopes are kept separate rather than averaging overlapping
modules. Interaction60-case run:99.64%line/95.09%branch. Text CPU scope:100%line/
98.95%branch. Native text scope: AvaloniaGlyphCache98.37%/80.37%, SkiaTextFrame100%/
97.5%. Automation10-case scope:98.8%/81.25%. Surface-only physical test scope:
96.22%/72%. Host input/native lifecycle coverage is incomplete; actual gallery execution
is not silently added to instrumented coverage. Final reports may add affected cases;
raw per-scope hashes and rates are retained in the evidence manifest.

Seeded independent CPU/GPU mask oracle56461206 exercises12 masks, alpha blending and
half-open clipping. Existing camera/selection/glyph/UTF16 CsCheck seeds remain in their
prior reports/tests. Malformed inputs, forged snapshots/indices,257ranges, capacity
boundaries, old snapshots, pending replacement, fault retirement, native-reader lifetime,
32pending requests, blocked output flush, duplicate IDs/properties and cancellation are
explicitly tested. Finite campaigns are not formal proofs or full Unicode conformance.

Stryker.NET5.2.0: new snapshot scope36/36killed and GlyphQuad28/28killed,100% scores,
no survivors/timeouts/runtimeerrors; compile errors/filtered candidates are excluded and
retained in raw reports. Controller/JSON and automation final campaign accounting is
recorded in evidence. Native per-mutant dispatcher reinitialization remains unsupported;
no native mutation score is claimed from false startup kills.

## Actual performance boundary

The current physical GPU timing probe uses256primitives plus256/4096 synthetic8x12
monochrome glyphs across16cached cells,30warmups/240measured frames. It measures host
validation/encoding/submission **and queue completion**, excluding shaping/rasterization,
readback and presentation. Each frame has3draws and measured0current-thread managed bytes.
It does not prove whole-application zero allocations or isolated GPU execution time.

| Target / glyphs | p50 ms | p95 ms | p99 ms | Worst ms |
|---|---:|---:|---:|---:|
|1280x720 /256|2.9306|16.6967|28.1920|33.1298|
|1280x720 /4096|2.6005|11.9315|17.8678|29.8349|
|3840x2160 /256|1.9597|14.2923|20.3562|29.2233|
|3840x2160 /4096|3.2614|14.5478|22.7589|35.3251|

These workstation runs overlapped ordinary development/verification activity. Nonmonotonic
medians are not scaling/speedup evidence. Tail times exceed8.33ms;120Hz is not qualified.
Input-to-display latency, GPU timestamps, native allocation counts and driver memory
are unmeasured. GPU payload counters report requested owned resources, not driver RSS.
The reusable BenchmarkDotNet GPU text class is present; a configured class alone is not
an executed benchmark result. The existing CPU command+geometry percentile probe also ran;
raw output is retained, excluding all raster/GPU/display work.

## Simulated review dispositions

These are simulated engineering perspectives, not external expert participation.
GPU architecture review checked snapshot immutability, wire bounds, ordered ranges,
queue replacement, atomic resize and native retention. Desktop/.NET review found and
fixed stale native animation callbacks across reattachment, stdout trace contamination
of MCP, missing NativeAOT child-window manifest and ignored rejected resize outcomes.
The resize regression is executed against an isolated original-behavior copy and fixed
source; final review/evidence records actual outcomes. EDA/numerical/verification review
findings are recorded with dispositions before final acceptance.

## Remaining qualification and risks

M3 delivers the original bounded interactive feature set; it does not close broad
VF-PLAT/VF-TEXT/VF-PERF requirements. Remaining M7 work: physical Linux and discrete GPUs,
macOS/native Wayland, multi-window/adapter/display mismatch, live monitor DPI/focus/input,
touch/trackpad device matrix, GPU texture composition with overlays, real input/display
tracing, forced native device/surface loss, native memory/endurance and final package SBOM.
M6 replaces the bounded linear scene scan when qualifying hierarchical/million-object CAD.
Atlas exhaustion is deliberate and explicit; multiple font faces/sizes/full scripts need
separate cache policy. Cold label shaping allocates on the UI owner and requires later
background/preparation work for streaming workloads. No120Hz,20ms latency,zero-copy,
whole-render zero-allocation or production-ready release claim is made.

## Completion follow-up evidence

The final physical RenderingTests run passes61/61 after adding all256atlas-cell pixel
checks and pending surface-present → resize → immediate disposal across three devices.
Native callback userdata returns to baseline. A disposed presentation InFlight counter
bug was fixed; an isolated old getter failed expected0/actual1, and fixed source passed.
The actual full-selection publication path also passes2/2:4096 high-ID rectangles publish
all fills/selected edges through ViewportFramePool and complete on the physical backend.

The response-size review reproduced a valid45,255-byte domain state becoming90,730bytes
when duplicated in structured and text MCP content. Compact text plus full structured
state fixes it; an actual official-client4096-ID test now passes. Automation17tests also
run CsCheck1000malformed suffixes, seed5646120508001 (one worker), deep valid-envelope
nesting, exact input-limit/+1, pending read/flush/disposal and null guards. Coverage for
that scope is97.61%line/81.81%branch. An offscreen finite cursor at1e308 after zoom0.1
previously overflowed world readout; the gallery now labels it outside the viewport.
Readout never substitutes a fake zero world value.

Native AOT exposed a startup race hidden by slower managed startup: MCP could select
while the native child was1x1. The sample now awaits an event-driven ready task: actual
laid-out physical extents and a published real frame, with a30second deadline, global
cancellation and terminal startup failure. No fixed polling is used in this production
admission path. MCP native resize is an accepted OS/layout request: result includes
requested controller state, actual current extents and explicit asynchronous semantics.
Window dimensions change through the UI adapter; the next actual surface extent becomes
authoritative. Layout reflow and OS constraints can adjust the requested dimensions.

Actual BenchmarkDotNet0.15.8 ShortRun (3warmups/3measured) completed4/4 physical cases.
See ../performance/m3-gpu-text-bdn.md for the unedited bounded result table. Means:
720p256glyph648.7µs;720p4096glyph1641.0µs;4K256glyph579.0µs;
4K4096glyph1382.3µs. Error intervals are wide. Inclusive MemoryDiagnoser measured48B/op
for720p4096glyphs and no reported allocations for the other cases; this differs in scope
from the standalone probe's current-thread0B/frame and cannot establish whole-frame
zero allocation. No scaling conclusion or120Hz qualification follows.

![Actual Windows GPU client](images/m3-completion-windows-gpu.png)

![Actual Linux Skia client at150% startup scaling](images/m3-completion-linux-150.png)

A generic automation executor must finish bounded work and honor cancellation. When the
32-request admission window is full, a per-request cancellation notification behind the
next request can wait for a credit; no priority-cancellation guarantee is claimed.
Global cancellation retires cooperative stream/read/write/admission waits. Arbitrary
caller streams that ignore asynchronous cancellation cannot be forcibly closed while
preserving caller ownership. This explicit generic-host limit is distinct from the
executed short typed-UI operations and EOF/global-token retirement tests.

## Reproduction commands

Use the pinnedSDK and the repository root. The C# runner creates a unique output tree,
sets GPU/software/desktop opt-ins explicitly per process, captures exact arguments,
coverage/logs and before/after source hashes, and rejects changed source inputs.
It does not silently count a software adapter as physical hardware.

```powershell
if (-not (Test-Path -LiteralPath (Join-Path (Get-Location) 'tools/QualificationRunner') -PathType Container)) { throw 'Use repository root' }
$root = if ($env:CODEX_ARTIFACT_ROOT) { $env:CODEX_ARTIFACT_ROOT } else { 'E:\Artifacts' }
if (-not (Test-Path -LiteralPath (Split-Path $root -Parent) -PathType Container)) { throw 'Artifact parent unavailable' }
if (-not (Test-Path -LiteralPath $root -PathType Container)) { New-Item -ItemType Directory -Path $root | Out-Null }
$env:CODEX_ARTIFACT_ROOT = $root
dotnet run --project tools/QualificationRunner -c Release -- --m3 --gpu --desktop
# Omit --gpu/--desktop for CPU-only checks. Windows is required for the public GPU child.
```

On a Linux desktop with installed native dependencies and SDK on PATH, use
`dotnet run --project tools/QualificationRunner -c Release -- --m3 --software-gpu --desktop`
for explicitly software-rendered qualification. DISPLAY/driver/native runtime setup is
host-specific; use the dependency guidance already recorded in M1. Software mode is
rejected outside --m3 and does not run the hardware-only timing/public Windows GPU host.

Mutation commands run from src/ViewportForge.Interaction, src/ViewportForge.Text or
src/ViewportForge.Automation with the matching root m3-*-stryker-config.json, SDK
MSBuild path and a unique external --output directory. The full controller/JSON run
and smaller strengthened targeted rerun have separate denominators; do not combine
scores. Rebuild normal test outputs after mutation instrumentation/restoration warnings.

For native publishing, restore and publish the gallery with the same RID and separate
per-project `-p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json` (linux-x64 on Linux).
Use --locked-mode / RestoreLockedMode=true for qualified lock files. Keep normal locks
unchanged, then run normal locked solution restore afterward. GalleryAutomationProbe
accepts either the managed gallery DLL or published native executable, with optional
--gpu. --smoke and --mcp are mutually exclusive because stdout has different contracts.
Native AOT executed on both platforms; no macOS AOT claim is made.

The input bound is32KiB payload excluding the newline; output64KiB includes its newline.
Large raw artifacts stay under the external run directory; committed reports/images
are bounded summaries. Native library/license final distribution audit remains M7.

## Mutation scope and measurement caveats

The full controller/JSON campaign completed771generated mutants:551killed,163survived,
1timeout,4uncovered,16compileerrors,36ignored;76.77%score. Independent assertions were
then strengthened for exact toggle IDs/primary selection, full4096boundary, cursor
revision/no-op behavior and all13schema argument names/types. A separately bounded
48-mutant targeted campaign then killed48/48,100%, with no timeout/survivor/error.
That100% is not substituted for or aggregated into the full76.77%scope. Normal outputs
were rebuilt afterward;65Interaction cases include one opt-in native GPU case.

Final Automation campaign152generated:58killed,9timeouts,41survived,6uncovered,
17compileerrors,21ignored;58.77%score. Baseline17tests passed and normal17tests passed
again after instrumentation restoration. Remaining fault/cleanup oracles are incomplete:
for example secondary cancellation after output failure and losing-operation observation
are not exhaustively challenged. Some survivors are default-equivalent channel options,
ConfigureAwait choices, diagnostic strings or checked arithmetic already bounded by a
fixed65536-byte buffer, but only obvious cases are reasoned equivalent; no formal mutation
adequacy claim follows. Further concurrency/fault-focused hardening is a release gate,
particularly before using the generic host with long-running asynchronous executors.

The CsCheck1000case Automation campaign is deliberately limited: invalidASCII'!' followed
by arbitrary byte suffixes tests early rejection/framing, not broad JSON/UTF8 conformance.
Separate deterministic valid RPC envelopes challenge depth and exact size boundaries.
No minimized counterexample arose in final finite campaigns. The old oversized-response
regression and isolated old resize/counter behaviors supplied concrete negative evidence.

The first reusable runner attempted all8steps:7runtime/build/benchmark steps passed,
but the instrumented full suite caught480managed bytes over20warm primitive frames.
A test-source strengthening also changed the captured source, so that run correctly
returned failure for both reasons. It is not reported as a successful qualification.
The isolated failing test subsequently passed both without and with Coverlet; a separate
long per-stage diagnostic found one624-byte submission occurrence and0bytes in poll/wait.
Allocation stack investigation and the final frozen rerun are recorded separately in
the evidence manifest. Do not erase this failure or broaden prior0-byte measurements
into an unconditional runtime/all-application guarantee.

## Final frozen measurement and acceptance

The reusable C# runner completed all8steps with exit0 and235unchanged captured inputs:
locked build, full coverage suite, CPU interaction, Skia desktop/MCP, GPU desktop/MCP,
and completed-GPU text timing. Windows269/269passed; Linux266passed/3explicitWindows-only
skips. Earlier254/253counts above are chronological evidence, not final counts.

The allocation regression was a measurement-boundary defect, not a production renderer
optimization. Sampled stacks showed xUnit comparer/Lazy/delegate/boxed-enum initialization.
A no-inline assertion-free helper retained the strict0-byte threshold and checks all50
submitted/completed frames; a globally escaping1024-byte control confirms detection.
External full61-case proofs passed with/without coverage; the updated62-case rendering
suite and final269-case run passed. Precise CLR initialization/reordering attribution
remains an inference, not a formally proven JIT explanation. No allocation test was
filtered, skipped or assigned a looser threshold to obtain the final pass.

Final qualified GPU probe (same synthetic workload and completion boundary as above):

| Target / glyphs | p50 ms | p95 ms | p99 ms | Worst ms |
|---|---:|---:|---:|---:|
|1280x720 /256|0.8934|6.0647|14.3407|16.7417|
|1280x720 /4096|2.5694|14.5905|18.8832|21.8712|
|3840x2160 /256|1.4217|10.9718|17.5790|33.2518|
|3840x2160 /4096|21.8946|46.5897|63.4235|76.5273|

All four measured0current-thread B/frame and720draws/240frames. Uploads were7,864,320B
for256glyphs and66,846,720B for4096glyphs over240frames; requestedGPU payload ranges
4,833,280–35,799,040B. Concurrent nativeAOT compilation materially changes the tail;
these results are not cherry-picked away in favor of the earlier quicker run or BDN.
CPU command+geometry final120/4096scene p50=.0543/.1637ms,p95=.0948/.3505ms,
p99=1.5532/2.0039ms,worst46.2910/34.9306ms;0B/op, excluding all rendering/display.

Final Release coverage scopes differ from earlier Debug/isolated figures: RenderingTests
measure WebGPU96.30%line/77.43%branch; InteractionTests measure Interaction99.12%/97.27%;
GlyphTests measure Text100%/98.95%; AutomationTests measure Automation97.18%/82.81%.
Native TextTests measure the Avalonia module69.62%/39.18%; live gallery process execution
is not merged into coverage. Class-level cache/frame figures above are separate scopes.
The manifest retains every package/report rate and SHA; no overlapping reports are averaged.

The newest Windows NativeAOT executable52FD2082…BA71FD1 passed hardware smoke6/6geometry,
147presentation completions, native resize and both SDKclient probes. Published/source
OFL bytes match. Linux NativeAOT smoke and SDK process probe including stderr tracing
also passed. The SDK probe itself runs under JIT, not a claimed AOT helper. An initial
forcedSW_HIDE launch produced no visible progress; a normalGUIlaunch passed. Hidden
launch is not used as GPU/presentation qualification. NativeAOT logs/images remain raw
external artifacts; no failed attempt is relabeled successful.

Double world values retain double representability limits; this is not arbitrary-range
high/low or integer-time qualification. Shader coordinates are rebased physical values,
not silently truncated absolute engineering coordinates. Live input/display tracing,
monitor transitions, broad hardware and generic long-running MCP cancellation/fault
hardening remain prioritized release gates. The next feature milestone is M4 analog
storage/reduction/streaming, reusing the existing independent envelope experiments.

Additional tooling limit: after successful final Linux suite/AOT/probes, a new invocation
of the software-mode qualification wrapper failed before its shell started with
WSL/Service/WSAETIMEDOUT. No wrapper steps ran and no host service was restarted.
The wrapper software-mode end-to-end path remains unexecuted; invalid-mode rejection was
executed, and the actual Linux266pass/3skip suite/software GPU and NativeAOT outcomes are
separate completed evidence. This external service failure does not relabel old results
as a new wrapper pass. The Windows strict-hardware runner completed all8steps.
