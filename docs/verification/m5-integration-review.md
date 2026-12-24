# M5 sample integration review and external SDK probe

This is an independent simulated integration review, not an external expert review.
Source review covers `samples/DigitalTimingViewer/Program.cs` lifecycle, readiness,
exact tick presentation and the shared command boundary. The process checks use the
real official ModelContextProtocol.Core 2.4.1 client and a visible native Avalonia
sample, rather than a duplicate controller. Baseline HEAD was
8a1888dee38fe8502a38b51cfe67141acb1673dc with the M5 worktree additions.

## Review findings

A demonstrated resize defect was reported to the implementation owner: requesting
800x400 from the initial 1120x562 viewport settled at800x381 on both Skia and WebGPU.
The sample computed one window-size delta before its wrapping help/status controls
relayout; the narrower width increased chrome height by 19 physical pixels. The owner-authorized fix makes help/status single-line with TextWrapping.NoWrap,
keeping chrome height stable. Both backend reruns settled exactly 800x400. The probe
retains an exact viewport size assertion. The result JSON intentionally contains
state only, so the probe does not require the legacy nativeResizeRequested marker.

Source inspection found the source handoff safe: the pending publication uses an
Interlocked ownership transfer; cancellation can dispose an unclaimed source without
leaving a later dispatcher callback to borrow it. Index construction failure disposes
the source; successful installation retains the source until host disposal. Hosts are
disposed before glyph cache and source. Skia readiness uses the drawn revision;
GPU readiness checks actual prepared geometry plus submitted/completed queue work.
Neither queue completion nor readiness establishes monitor presentation latency.

Exact tick text uses integer formatting. Projection is delegated to the controller's
rebased Int128 arithmetic. Four-state values use binary X/Z formatting rather than
converting unknown state to zero. The inspection display and measurement labels
never cast an absolute engineering tick to double. These are source-inspection
observations, not additional execution coverage.

## External process verification

`tools/GalleryAutomationProbe/DigitalProbe.cs` adds a `--timing` route while preserving
legacy viewport and waveform routes. The digital route checks all 13 discovered tools,
near-long.MinValue exact string extents, X/Z held bus inspection, Int128 B-A,
zoom/pan/history/box operations, rejected malformed command revision preservation,
actual resize dimensions, final transition snap and clean EOF exit0. Five startup
negative cases check invalid widths0/65, event count127/missing and mcp+smoke conflict;
each must emit diagnostics, no stdout and exit2 before opening a GUI.

The external transport provides no layout notification; a single bounded 250 ms settling
delay precedes an authoritative command query. Source publication/readiness remains
event-driven. No new dependency was introduced. SDK 10.0.404 build passed with 0 warnings
and 0 errors. The initial managed Skia and WebGPU runs passed startup, discovery, exact
extent, X/Z, measurements and malformed command assertions, then failed the genuine
800x381 resize result. Final reruns after the stable-height fix pass all 13 tool calls, exact 800x400 resize,
final transition snap at -9223372036853675818 and clean EOF exit0 on both backends.
Both visible smoke processes also exit0: physical 1193x603, prepared 4, glyphs 43.
GPU adapter: integrated D3D12, driver 31.0.101.2141. No monitor latency was measured.

Artifacts root is the existing `.run-path` directory
`E:\Artifacts\ViewportForge\windows-x64\m5-20261206-014601`.
Exact commands (PowerShell, from this checkout after verifying directories):

```powershell
$run = Get-Content -LiteralPath '.run-path'
if (!(Test-Path -LiteralPath $run -PathType Container)) { throw 'Missing run' }
dotnet build tools/GalleryAutomationProbe -c Release --artifacts-path "$run/m5-sdk-build"
dotnet "$run/m5-sdk-build/bin/GalleryAutomationProbe/release/GalleryAutomationProbe.dll" "$run/viewer-build/bin/DigitalTimingViewer/release/DigitalTimingViewer.dll" --timing
dotnet "$run/m5-sdk-build/bin/GalleryAutomationProbe/release/GalleryAutomationProbe.dll" "$run/viewer-build/bin/DigitalTimingViewer/release/DigitalTimingViewer.dll" --timing --gpu
```

Additional commands: build the viewer with `dotnet build samples/DigitalTimingViewer -c Release --artifacts-path "$run/viewer-build"`; run its DLL with `--smoke --events 10000 --width 8`, then the same plus `--gpu`.

Build and execution logs: `m5-sdk-build.log`, `m5-sdk-skia.log`, `m5-sdk-gpu.log`.
`m5-viewer-build.log`, `m5-smoke-skia.log` and `m5-smoke-gpu.log` retain the final build/smoke outputs.
`m5-sdk-source-hashes.txt` records SHA256 of viewer and probe source.
No separate probe coverage instrumentation or mutation campaign ran; line/branch
coverage for this process harness is unmeasured. Core/controller coverage and mutation
are reported by their owners. Native AOT qualification is recorded below; rendered-image visual qualification remains
a separate parent-owned check. A passing process probe alone does not qualify those.

## Windows native AOT qualification (before final controller freeze)

Using SDK 10.0.404, the actual Native AOT publish completed with exit 0 and no
warning/error lines. The command uses a separate RID lock path globally, including
referenced projects:

```powershell
dotnet publish samples/DigitalTimingViewer -c Release -r win-x64 -p:PublishAot=true -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json --artifacts-path "$run/m5-aot-build"
```

The native target is `$run/m5-aot-build/publish/DigitalTimingViewer/release_win-x64/DigitalTimingViewer.exe`.
The SDK probe automatically detects an executable target; no `--native` switch exists.
Both native Skia and WebGPU SDK runs passed all 13 commands, five startup negative
cases, exact ticks/X/Z/measurement assertions, actual 800x400 resize, final snap and
clean EOF shutdown exit 0. Both normally visible native smoke processes exited 0;
Skia prepared 2 frames and GPU prepared 4, physical 1193x603, 43 glyphs.
GPU used integrated D3D12 driver 31.0.101.2141. These are smoke observations, not
monitor-latency qualification. WinExe shell invocation does not wait; recorded native
smoke explicitly starts Diagnostics.Process, reads redirected streams, waits with a
60-second deadline, and checks the process ExitCode.

Native executable SHA256:
`1C009A64DD5D1B5D9B6C2C4EC946ADC859C02AC8180CB725CA2D032F1E6E6B11`.
Viewer Program SHA256:
`C7D57FD53E014DD4F73746B6C8F2A877D32542A67085AD4A6E4FE4B4375FDEEB`.
Probe source SHA256:
`E316EE8F8A452ED1C7B138356B93F1516FB82CB287B76FC288DD2B6757CCCDCB`.
Full runtime and source hashes are in `m5-aot-source-binary-hashes.txt`.
Normal `dotnet restore samples/DigitalTimingViewer --locked-mode --artifacts-path "$run/viewer-build"`
passed afterward, and all snapshotted canonical non-AOT lock hashes remained unchanged.
Logs are `m5-aot-publish.log`, `m5-aot-sdk-{skia,gpu}.log`,
`m5-aot-smoke-{skia,gpu}.log`, and `m5-aot-normal-restore.log`.
The final source-freeze qualification below supersedes these earlier native results.

## Real 100M mapped viewer smoke

The managed viewer was rebuilt before this run: exit 0, no warnings/errors. It opened
the existing independently checked 100,000,000-record fixture, length 3,200,000,000 bytes:
`E:\Artifacts\ViewportForge\m5-digital-probe-20261206-094825\digital-v1-100000000.le32`.
The file was not regenerated or copied. Actual normally visible Skia and GPU viewers
ran sequentially, with a 180-second process deadline and explicit process ExitCode.

Arguments: `--mapped FILE --smoke --width 8` and the same plus `--gpu`.
Both passed with events=100000000, first=-9223372036854775808,
last=-9223372036754775809, physical=1193x603, glyphs=44, exit 0.
Skia prepared 2 frames; GPU prepared 4, using the same integrated D3D12 driver.
Measured end-to-end process durations were 10982.3194 ms (Skia) and 7980.4531 ms
(WebGPU). Each duration includes process startup, mapped validation, index creation,
geometry/text/frame work, smoke commands/resize and shutdown. It is not isolated
render time, steady-state throughput, GPU completion latency or presentation latency.
These are single runs with uncontrolled workstation/cache contention; no comparative
speedup claim follows. The smoke records actual frame progress and executes real
commands against the mapped 100M data, extending the earlier CPU-only qualification.

Logs: `m5-viewer-100m-build.log`, `m5-viewer-100m-{skia,gpu}.log` and
`m5-viewer-100m-{skia,gpu}-result.txt`. Source/binary hashes are retained in
`m5-viewer-100m-source-binary-hashes.txt`. Existing CPU map/index/query timings remain
separate in m5-large-data-results.md. No coverage instrumentation or mutation campaign
ran inside these native/large-data viewer processes.

## Final frozen-source Windows acceptance

The controller owner froze source SHA256
`31C84815532A5CDC4889CD30E4238D1CBB7DC13AC9385344D300E5275E6D95DA`, including
camera-change snapped-cursor invalidation. It matched before final publish and after
all checks. The preceding 100M viewer runs used this same frozen source.

Final Native AOT publish used the same command/RID lock separation documented above,
completed exit 0 and produced no warning/error lines. Final managed and native Skia
and WebGPU SDK probes all passed: 13 tools, five startup negative cases, exact tick
strings, Int128 A/B delta, X/Z inspection, history/box commands, rejected malformed
command revision preservation, observed 800x400 viewport, last-event snap and EOF
exit 0. Final normally visible managed/native smoke also passed on both backends:
physical 1193x603, glyphs 43, Skia prepared 2 frames, GPU prepared 4; all exit 0.
This closes the Windows sample integration checks executed here, rather than a
broader claim of monitor presentation latency or coverage of every platform.

Final native EXE SHA256:
`7866399A5AFB03F3CC2315351C392865D6CE62D508CAA4CABC81679BB9F7BD56`.
Managed viewer DLL SHA256:
`4A48B8BB79C52E68CA21008979906A7510E0C2C2139FA84422E3207AD9CFE6B2`.
Managed Waveforms DLL SHA256:
`EE3EE89CD93C38D8199C79F7118DAF740B72F03D0662AC09E6388D1602907ADC`.
Program/probe hashes remained the values listed in the earlier AOT section.

Final normal locked restore passed exit 0. Every canonical non-AOT lock hash in
`m5-final-normal-locks-before.json` remained unchanged (zero changes). Final evidence
files under the artifact run are `m5-final-aot-publish.log`,
`m5-final-{managed,aot}-sdk-{skia,gpu}.log`,
`m5-final-{managed,aot}-smoke-{skia,gpu}.log`, `m5-final-normal-restore.log`, and
`m5-final-source-binary-hashes.txt`. Final commands are identical to those above with
these distinct log filenames. The harness/native processes were not coverage-
instrumented; library line/branch coverage and mutation are separate reports.

## Final shutdown correction and regression (supersedes earlier sample hashes)

Final review identified that the earlier observing continuation did not keep the
application alive while workers completed. The accepted fix selects explicit desktop
shutdown. Window.Closed cancels work, disposes UI hosts, awaits loading/MCP/smoke while
the dispatcher remains available, then terminates the lifetime with the retained
failure code. Disposal failures are recorded without skipping worker observation.
No worker awaits this handler, avoiding a cyclic shutdown wait. Mapped validation
and hierarchy construction are not immediately cancellable; shutdown waits for the
in-flight operation. This does not qualify forced OS session termination.

`DigitalShutdownProbe.cs` adds the test route:

```powershell
dotnet "$run/m5-sdk-build/bin/GalleryAutomationProbe/release/GalleryAutomationProbe.dll" --timing-close-load VIEWER_TARGET EXISTING_100M_FILE
```

The official probe waits for the opt-in worker-start stderr notification emitted by
the Window.Opened task, sends real native WM_CLOSE, and asserts a worker-drained
notification, no MCP-admission notification, empty protocol stdout and exit 0.
It uses the existing 3.2GB/100M fixture, not a simulated loader or fixed settling delay.
Both managed and Native AOT versions passed. Initial harness WaitForInputIdle was
unsupported for the managed dotnet console host; it was replaced by the existing
Window.Opened/worker notification before successful runs. Diagnostic tracing is
opt-in via VIEWPORTFORGE_SHUTDOWN_TRACE=1 and uses stderr only.

After the final trace/assertion changes, viewer and probe builds passed with no
warnings/errors. Final Native AOT publish passed exit 0, with the same separate global
RID lock property documented above. Managed and Native AOT each passed ordinary
Skia and GPU SDK probes (13 tools, five startup negatives, exact ticks, X/Z,
Int128 measurements, malformed-command atomicity, settled 800x400, snap and EOF exit 0).
Managed and Native AOT also each passed both normally visible Skia/GPU smoke paths,
physical 1193x603 and 43 glyphs. Skia prepared 2 frames; GPU prepared 4. A malformed
one-byte mapped file failed through the background loader with managed exit 1,
confirming that explicit shutdown retains the failure result instead of returning 0.
The normal locked restore passed; all canonical non-AOT lock hashes remained unchanged.
Library production was untouched: controller retained frozen hash 31C848... throughout.
The earlier 100M loaded/render smoke results remain scoped to their recorded binaries;
this final 100M test specifically qualifies closing while mapped work is in flight.

Final hashes after shutdown fix:

| Artifact | SHA256 |
|---|---|
| DigitalTimingViewer/Program.cs | 0FE33757D150FD626D71ACE4460C85C8143353E9FF79E344321F941630609195 |
| DigitalShutdownProbe.cs | 737B05A8497ED793255FF5A9C34AF75D524B04E8A0F9339967F9B6FFF7CE566D |
| GalleryAutomationProbe/Program.cs | EB12A4C1EE555C05813233480E9FEF1AFC65617E44D6DCF41AB6B99A776841B2 |
| Native viewer EXE | 124FE2C2AD6A83185D8822766FFD13A56257F9498A8DCE2412B32F6D9256E178 |
| Managed viewer DLL | 1BDBBC519D03EA40564E452AE4F0DF88E251D83E7D874FB5666594E6A9D268C1 |
| Probe DLL | A5AC3DF4EA78544A47E40B930FC448F843EA0B80F0065D33145DBFBD6A14FED3 |

Bulk evidence: `m5-shutdown-{viewer,probe}-build.log`,
`m5-shutdown-final-aot-publish.log`, `m5-shutdown-close-{managed,aot}.log`,
`m5-shutdown-{managed,aot}-sdk-{skia,gpu}.log`,
`m5-shutdown-{managed,aot}-smoke-{skia,gpu}.log`,
`m5-shutdown-malformed-mapped.log`, `m5-shutdown-normal-restore.log`, and
`m5-shutdown-final-hashes.txt`. No line/branch instrumentation was applied to sample
or probe code; library coverage and bounded mutation remain separate evidence.
