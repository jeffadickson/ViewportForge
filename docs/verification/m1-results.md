# M1 feasibility results — 2026-12-03

## Verdict and exit scope

The bounded M1 executable trials are delivered: standalone raw WebGPU, Avalonia raw
WebGPU native child, and Avalonia/Skia render equivalent procedural and persistent
irregular workloads. Windows Intel hardware and Linux llvmpipe software run them;
Windows and Linux Native AOT executables run reference and presentation checks.
This is a feasibility exit under ADR0004, not production platform qualification.
All broad production StrictDoc requirements remain Draft. M2–M7 are not implemented.

The production composition risk is unresolved. The actual Windows compositor advertises
D3D11 shared-image handles/keyed mutex and no semaphore types. Pinned Avalonia consumer
source makes a GPU snapshot copy; the pinned WebGPU binding lacks the Dawn shared-memory,
fence and adapter-LUID bridge. Linux's attached compositor reports interop unavailable.
No shared-image producer import, matching adapters or zero-copy composition is claimed.
Keep Skia and the native-child fallback; do not freeze production contracts around
an assumed bridge. See research/m1-composition.md and ADR0003/0004.

## Executed environment and provenance

- Windows11 10.0.26300.10075, Intel i5-10505, Intel UHD630 integrated GPU,
  D3D12 driver31.0.101.2141. SDK10.0.404/runtime10.0.15.
- WSL Ubuntu24.04, SDK10.0.404/runtime10.0.15; Vulkan llvmpipe Mesa25.2.8,
  LLVM20.1.2, AdapterType.CPU. X11/XWayland presentation, not native Wayland.
- Avalonia.Desktop11.3.23, WebGPUSharp0.5.8 with packaged matched Dawn,
  SkiaSharp2.88.9, xUnit2.9.3, CsCheck5.0.1, Coverlet6.0.4,
  Stryker.NET5.2.0, BenchmarkDotNet0.15.8. No new package dependency was added.
- Implementation commit: `109963036efd1ae8ecaac7b6938b86cd1e546477`.
- Final Windows qualification ID: `qualification-20261204T043001726` (UTC).
  24/24 process steps passed, no timeouts, source inputs unchanged before/after.
  Bulk logs/reports are under the checked project artifact root, not committed.
- `m1-source-hashes.json` records relative paths and exact tested checkout-byte SHA256
  hashes. Git normalizes text to LF; these byte hashes may differ after a fresh
  checkout with normalized line endings. They are not claims about raw report hashes.
  Earlier raw-ownership and initial-results reports remain historical evidence.

## Implementation and observed behavior

RawGpuProbe now creates and owns surfaces, negotiates formats/present/alpha capabilities,
frees capability arrays, releases acquired frame textures/views in finally blocks,
and drains before target replacement. Zero dimensions suspend without acquisition;
Render returns false for suspension/acquisition skips so they cannot count as submitted
frames. No GPU framebuffer readback occurs on the normal path. Waits are bounded.

Native desktop smoke checks assert actual successful submissions, size changes, command
effect and application-reference cleanup. Avalonia checks also challenge cancelled close,
minimized rendering suppression and resume. Wheel adapters invoke one typed count command;
Windows uses WM_MOUSEWHEEL and Linux uses actual XSendEvent button events. Skia smoke
injects the shared command adapter, not physical pointer input. HWND callback exceptions
are latched and rethrown through a managed boundary; delegates remain rooted until detached.

The irregular trial allocates/prepares a bounded16384-instance buffer and uploads262144
bytes once. Frame encoding uploads0 bytes. Skia caches equivalent instances. Integer-pixel
reference tests verify full1024x512 outputs for counts1/129/16384; native tests additionally
exercise count8193 after target recreation. GPU colors allow1/255 BGRA quantization,
alpha/coverage exact; Skia pixels are exact. Geometry is relative binary-exact f32;
this does not implement double-world/integer-time precision, AA or engineering symbols.

Linux child integration initially failed because an inherited ARGB visual advertised
premultiplied alpha that Dawn's Vulkan swapchain rejected. An explicit default-screen
24-bit visual and owned colormap fixed the executed child trial. Header sizeof/offsetof
checks support the Linux LP64 ABI; arbitrary screen/visual selection remains unsupported.

Linux startup scale1,1.5 and2 was exercised using Avalonia's actual scaling-provider
environment overrides. At1.5 the observed viewport changed from1280x682 DIP to1920x1023
physical pixels, then1600x862 DIP to2400x1293 pixels after resize. These checks are not
live OS monitor DPI transitions. Before-close scaling is logged; querying after close
resets the disposed TopLevel's scaling and was corrected in diagnostic output.

![Linux uploaded viewport at 150 percent startup scaling](images/m1-linux-150.png)

The actual X11 window capture above was visually inspected: scaled status text and the
irregular cyan workload are visible with a clean header/viewport boundary. It is not a
pixel golden test or hardware-GPU evidence. Screenshot SHA256:
`289AAA9A05DA246C8D9E25AD9CE8B6624D4775EB8A99BA1F9CFA1408ABC67EF5`.
Windows computer-use capture returned the lock screen, so Windows visual QA remains open.

## Tests, coverage, mutation and AOT

| Executed scope | Pass / fail / skip | Line coverage | Branch coverage |
|---|---|---|---|
| Windows CPU-only | 58 / 0 / 6 |103/885 =11.64% |55/760 =7.24% |
| Windows native + physical GPU + HWND opt-ins |64 / 0 / 0 |364/885 =41.13% |198/760 =26.05% |
| Linux native software opt-in |63 / 0 / 1 (Windows HWND test) |35.36% of885 lines |23.81% of760 branches |

Coverage is the experiment assembly, not test code. Desktop child processes are not
coverage-instrumented; large GUI/legacy backend sections remain unmeasured. In Windows
native scope IrregularWorkload and ProbeInteraction have100% line/branch; NativeCompletion
100% line/92.3% branch; RawGpuProbe83.67% line/56.54% branch. These do not prove correctness.

Negative checks reject invalid modes, nonnumeric/overflow dimensions and invalid bounds.
CsCheck campaigns use reproducible seed `1234567890123`,10000 cases per recorded property:
workload bounds, malformed dimensions, callback status, saturating commands and irregular
geometry. CPU tests independently compare the complete forward coverage mask with the
inverse integer oracle, and challenge the entire outside perimeter/extreme coordinates.
Native tests exercise malformed shader construction, repeated lifecycles, abandoned
nonnull results, pending callback shutdown, resize/suspension and disposed operations.

Final CPU-only mutation scope: Workload, NativeCompletion, IrregularWorkload,
ProbeInteraction, FrameMeasurements.1595 candidates;94 compile errors;13 no-coverage;
22 block-filter exclusions;1313 mutate-filter exclusions;153 tested:144 killed,
6 survived,3 timed out,0 errors. Stryker score88.55% (includes its no-coverage denominator).
Two survivors substitute unsigned shifts after index validation proves nonnegative input;
three change diagnostic strings; one removes NativeMemory.Free. The latter is a real
native-memory-observability gap: logical counters cannot detect a native leak. No claim
of complete mutation adequacy or native memory reclamation. Raw unsafe GPU handles were
not mutation-tested. Initial score83.73% led to stronger boundary/initial-state tests.

Windows and Linux `PublishAot=true` use separate RID lockfiles and isolated artifact
paths. Both published native executables pass uploaded references, standalone native smoke
and both Avalonia/WebGPU and Avalonia/Skia smoke. The Windows compositor capability query runs in AOT. No AOT
claim is inferred only from a publish setting. Canonical locked restore is preserved.

## Performance boundaries and actual samples

Windows final qualification:16384 instances,20 warmup frames then240 samples. Times below
are calling-thread encode+submit+queue completion, not GPU timestamps, display/presentation
latency or whole application frames. System contention is not controlled; do not infer
speedups across different filled-pixel workloads.

| Workload / viewport |p50 ms|p95 ms|p99 ms|worst ms|current-thread B/frame|
|---|---:|---:|---:|---:|---:|
| Procedural1280x720 |0.6721|3.2687|7.1156|7.4055|2.00|
| Uploaded1280x720 |0.7872|4.3758|8.1168|8.3160|0.00|
| Procedural3840x2160 |2.2318|9.7668|10.3420|10.4314|2.00|
| Uploaded3840x2160 |1.6826|8.0155|8.4315|8.7376|2.20|

These samples do not establish the120Hz/8.33ms objective. The standalone FIFO presentation
trial blocks around16.67ms on this display. Desktop timing includes startup and only the
bounded first4096 successful frames: raw encode/submit/present-return or Skia lease/draw
return. It excludes compositor completion/display latency, other threads and UI command
allocations. Observed AOT raw native/child scopes reported0B/frame; JIT samples vary.
No general allocation-free rendering claim follows. GPU timestamps, native/driver/GPU memory,
input-to-display latency, streaming contention and large engineering datasets are unmeasured.

BenchmarkDotNet ShortRun completed all four cases (one launch, three warmups/three
measurement iterations), without failed/NA rows. Mean and 99.9% error halfwidth in ms:

| Viewport / uploaded |Mean ms|Error ms|StdDev ms|
|---|---:|---:|---:|
|1280x720 / false|0.8842|1.8429|0.10102|
|1280x720 / true|1.0443|1.6217|0.08889|
|3840x2160 / false|3.1206|2.1116|0.11575|
|3840x2160 / true|2.0707|5.1842|0.28416|

The wide intervals make these smoke measurements unsuitable for ranking backend speed.
MemoryDiagnoser reports `-` for allocated bytes; direct per-frame JIT samples above show
nonzero allocations in some scopes. Do not substitute BDN aggregate iteration statistics
for individual frame percentiles or claim whole-UI zero allocation. No task-owned GPU
campaign ran concurrently with BDN; ambient workstation contention was not controlled.
Exact commands are in m1-reproduction.md.

## Review, CI and remaining gates

Simulated independent source review found no blocking defect in the bounded normal paths.
Earlier review findings corrected exception escape from WndProc, false submitted-frame
counts on skipped acquisition, delegate roots and bounded X11 disposal draining. Uploaded
code also received disclosed self-review. These are simulated perspectives, not external
expert participation. No forced timeout/loss, hostile destruction race or driver leak
campaign was executed. CLI flags require numeric placeholders before switches, as documented.

StrictDoc export parses all19 stable IDs; Sphinx warning-as-error build and generated C#
XML docs are checked locally. GitHub Actions definitions remain unpushed/undispatched;
there is no remote configured. Headless CPU CI never implies GPU qualification.

Remaining: imported-image producer bridge and matched wgpu-native executable comparison;
physical Linux/macOS/discrete-adapter matrix; native Wayland; live DPI/focus/touch/multi-window;
forced surface/device loss; independent native/GPU memory instrumentation and endurance;
release notices/SBOM; production precision, text, primitives, data and command/MCP APIs.
Prioritize compositor integration before freezing M2 contracts. See roadmap for remaining
effort estimates; do not count these gaps as implemented or verified.
