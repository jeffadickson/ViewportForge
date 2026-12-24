# M5 digital waveform verification — 2026-12-06

Status: bounded M5 implementation complete, with qualification limitations below. Base
commit8a1888d on codex/m5-digital-timing; storage6605db0 and controller7916dc5.
No remote,
push or CI dispatch. Individual reports retain source hashes and exact scopes.

- Data: copied/mapped canonical events,1..64-bit 0/1/X/Z, exactInt64 ticks and Int128
  interval ends. See m5-data-results.md and m5-independent-review.md.
- Controller: integer camera, exact snapping and signed cursor delta, bounded
  history/geometry, detailed edges and conservative LOD. See m5-controller-results.md.
- Native integration: Skia and Intel UHD630 D3D12 pass all13 official-SDK tools,
  exact JSON ticks, X/Z, atomic malformed rejection, settled800x400 resize, EOF and
  smoke. See m5-integration-review.md. Initial wrap-sensitive resize failed and was
  fixed by keeping help/status height stable.
- Large data: independent oracle passed100M transitions (3.2GB file,134217728-byte
  hierarchy), managed and NativeAOT.4096-query CPU p50/p95/p99/worst:
  9.9093/11.9016/13.1470/13.8853ms managed. Warm query0B/control152B. These exclude
  geometry/GPU/display. See m5-large-data-results.md and m5-large-data-evidence.json.

Final full Windows suite:457passed,0failed,0skipped with physicalGPU/desktop opt-ins.
Final union20Coverlet reports:2627/3575lines73.4%,2981/4460branches66.8%,16assemblies
including experiments. Final Linux suite:454passed,0failed,3Windows-only skips;
software Vulkan/llvmpipe and Xvfb, not physical Linux qualification. Linux union18
reports:2534/3575lines70.8%,2884/4460branches64.6%. Linux source snapshot controller
SHA256 matches31C84815532A5CDC4889CD30E4238D1CBB7DC13AC9385344D300E5275E6D95DA.
Sample/probe entry points are unmeasured. Digital-class coverage has its own scope.
SDK10.0.404/runtime10.0.15. Do not compare different coverage scopes as equivalents.

Real StrictDoc0.33.0 export and Sphinx9.2.0 warnings-as-errors build passed after
m5.sdoc/ADR0012. The bounded requirements trace to the named tests and reports;
Verified status does not imply releasewide or exhaustive correctness.

Manual real-Skia visual inspection confirmed near-Int64.MinValue tick labels,
overview activity, zoomed bus edges, orangeX/blueZ and cursorA selection. This is
not a golden-image comparison. Dense overview is conservative activity; it does
not decode every bus value. GPU execution is separately exercised by smoke/probe.

Both native adapters passed real100M mapped-viewer smoke. After the shutdown fix,
managed and WindowsAOT again passed both SDK/smoke paths. Both also passed native
WM_CLOSE during100M mapped preparation: worker start observed, all workers drained,
no MCP admission, exit0. Explicit desktop lifetime keeps the dispatcher alive for
cancelled publication cleanup. Cancellation waits for synchronous mapping/index work;
it does not interrupt that work immediately. Final binary/source hashes and separate
RID-lock/normal-restore evidence are in m5-integration-review.md.

Final mutation outcomes (separate scopes, not summed): Data259killed,31survived,
31timeout,2uncovered; Controller/JSON326killed,123survived,26uncovered,0timeouts.
Compile/filter details and incomplete historical campaigns are in the two reports.
Timeouts are inconclusive. Survivors remain test gaps/equivalence candidates, not
proof of defects or correctness. DigitalData coverage89/89lines135/136branches;
controller99.01%lines90.79%branches; JSON100%lines/branches. Sample/probe coverage is
unmeasured. Mutation scores alone are not acceptance evidence.

An earlier Linux snapshot caught the six camera/snap regression failures before its
source fix, and an older allocation test measured7968bytes rather than0 under
coverage. The final fresh snapshot passed both. The allocation failure was not
independently root-caused and is retained as a repeatability limitation, not called
a fixed production defect. Three subsequent isolated covered invocations of the same
allocation test all passed; these finite reruns do not establish its original cause.
Initial logs remain `/tmp/viewportforge-m5.bgsnOp`;
final snapshot `/tmp/viewportforge-m5.Hi5PFt`, bounded logs copied to run/linux-final.

Two simulated final review passes found no additional demonstrated numerical
correctness blocker. Shutdown and evidence-freshness findings were addressed;
see m5-final-review.md. Broad
hardware, mixedDPI, device-loss/endurance, native allocation totals,120Hz and input
latency remain unqualified. No VCD/FST parser. Raw mapped sample extent ends at
the final event; library callers may specify longer holds. Camera stays in source
extent. Bulk artifacts resolve from `.run-path`; large fixtures remain local.
