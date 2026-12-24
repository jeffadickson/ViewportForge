# Navigation and surface retirement | VF-NAV-01

2026-12-24, Windows x64, .NET 10, base 340da73. Opt in by setting
WebGpuViewportHost.LowLatencyNavigation before dispatching Pan or Zoom.
Existing clients retain the animation-only loop by default.

After synchronous state and label publication, one render-priority
dispatcher post handles the latest revision. The native window procedure
does no nested rendering. The generation check rejects stale posts.
The animation callback remains scheduled for resize, retry and retirement.
Once navigation is active it skips unchanged presentations between
quarter-second refreshes. The callback still runs when idle.

The owner polls render and presentation futures without waiting. Two
occupied presentation slots defer publication. A second render poll after
a successful present can reclaim signaled work early. Backend FIFO policy,
completion ownership and three physical slots are unchanged. Native input
bursts may coalesce. NextFrameAsync wakes on a host attempt, so consumers
must check counters again. Detach and disposal cancel pending waits.

FreshPresentations counts successful present submissions since attachment
that carried new content. PresentationTicks measures owner-thread elapsed
time in TryPresent including any blocking. Neither measures physical
scanout. A fresh render can be text-only, so the downstream qualification
also checks that every pan moves the camera, requires exactly 100
completed renders and 100 fresh presentations and drains pending work.

## Verification

Intel UHD Graphics 630, D3D12 driver 31.0.101.2141, 1060×437,
Downstream desktop, 34816.fst with nine rows and a 68-tick window.
Three 100-pan runs took 1.735279, 1.748084 and 1.767886 seconds
(57.13 distinct updates/s combined). The two interleaved original
runs took 2.186711 and 2.285395 seconds (44.72 renders/s). Mean
dispatcher-observed render completion was 33.98 ms versus 44.38 ms.
The 60 Hz goal remains open. There is no hardware input-to-photon
measurement. The downstream workload and raw logs are external to this repository.

Build the Avalonia adapter using dotnet build src/ViewportForge.Avalonia
-c Release --no-dependencies --no-restore with existing Release references.
The measured adapter DLL SHA-256 was
`661D04BC4E4469CD0F32E1B2936C65B06EA57440ECB4FD59C9355140D3C59892`.
The local checkout included pre-existing producer and envelope work in
WebGPU and Data which was left outside this change. The integration
timings describe that workspace. No clean-base runtime or other platform
was qualified.

With VIEWPORTFORGE_NATIVE_GPU_TESTS=1 and
VIEWPORTFORGE_ALLOW_SOFTWARE_GPU=0, dotnet test
tests/ViewportForge.RenderingTests -c Release --no-restore
-p:BuildProjectReferences=false --filter
'FullyQualifiedName~SurfacePresentationTests|FullyQualifiedName~FrameScheduler'
--collect:'XPlat Code Coverage' passed seven, zero skipped. These check
underlying backend lifetimes and scheduling, not host callback ordering.
StrictDoc HTML export succeeded. No new Stryker or detach-race campaign.


A separate Coverlet 10.1.0 desktop drive covered 58.05% of adapter lines
and 39.31% of adapter branches. Instrumented timings were excluded.

## VF-NAV-02 follow-up on 2026-12-24

Set LowLatencyNavigation before attaching to prefer advertised Mailbox.
VIEWPORTFORGE_FIFO=1 preserves the original preference. Selection is
per attachment. The original ConfigureSurface(HWND) overload is unchanged
for existing callers. A full queue gets one extra background retirement
probe per successful presentation at most, guarded by the attachment
generation. Mailbox can replace images before scanout.

On the same Intel adapter and dimensions, the downstream desktop with
coalesced status controls completed three 1200-pan drives in 31.203160 s
combined, 115.37 distinct submissions/s. The slowest 60 submissions
ran at 86.41/s. Dispatcher-observed render completion p95 was 35.57 ms.
This exceeds the throughput goal for this workload. Windows reported
59 Hz and visible frames were not measured. The FIFO control with synchronous status reached 58.46 submissions/s.

Build WebGPU before Avalonia using the same Release flags. The test
command above passed 8, zero skipped, including 512 mode lists (seed
52357), both preferences and empty input rejection. WebGPU coverage
was 67.84% lines and 46.10% branches, SurfacePolicy.cs 85.71% and
100%. Separate Coverlet desktop drive covered 59.40% lines and 40.26%
branches of Avalonia. No new mutation or teardown stress campaign.
