# M5 final independent requirements/code/evidence review

Two simulated review passes used numerical, ownership, application-integration and
qualification perspectives. One reviewer also implemented the sample shutdown fix;
a second performed read-only requirement/code/evidence inspection and independently
identified stale manifest fields/hashes. No external expert participated. No Data/controller production
changes were made during this review. Controller source remained frozen at SHA256
`31C84815532A5CDC4889CD30E4238D1CBB7DC13AC9385344D300E5275E6D95DA`.

## Scope and bounded verdict

Reviewed m5.sdoc, ADR0012, the requirements traceability table, m5-results/evidence,
Data and Waveforms production code, digital regression/property/negative tests,
large-data evidence and real process integration reports. The reviewer directly ran
the Windows managed/native SDK and smoke checks recorded in m5-integration-review.md.
Full-suite counts and library coverage below are assessed from their owners' reports,
not claimed as a new independent execution of those suites.

The reusable exact-time digital storage, immutable reduction hierarchy, bounded
controller and native sample are ready as the bounded M5 implementation. No new
unresolved Data/controller correctness blocker was demonstrated. Full acceptance must
retain the final mutation disposition and the concrete platform/performance
limitations below. This is not qualification of a general-purpose waveform application,
format reader, 120 Hz renderer or production-wide zero-allocation guarantee.

## Findings and dispositions

Final root disposition: both managed and nativeAOT close-during100M-load regressions
passed, as did their ordinary Skia/WebGPU SDK/smoke reruns. Controller mutation
completed326killed123survived26uncovered0timeout; normal100tests passed afterward.
Data mutation and normal58test recovery are recorded separately. The final manifest
was refreshed after these reports, includes sample/probe/manifest/build inputs and
is checked against current files before commit. These resolve the conditional
acceptance items below within the bounded scope; historical review statements remain
as observations at review time. Remaining mutation gaps are explicit in their reports.

1. Shutdown observation gap, accepted and corrected. The earlier Closed handler
   attached an observing continuation but let the desktop lifetime end immediately.
   That did not demonstrate draining a mapped validation/index worker before process
   exit. The sample now selects explicit desktop shutdown, cancels and disposes the
   UI hosts, keeps the dispatcher alive while awaiting loading/MCP/smoke, and only
   then shuts down with the retained failure code. Disposal errors do not skip worker
   observation. Workers never await the Closed handler, avoiding a shutdown task cycle.
   A new official-probe route waits for an opt-in worker-start notification from the
   Window.Opened task, delivers real native WM_CLOSE during the existing 3.2GB/100M
   mapped load, requires the drained marker, zero protocol output and process exit 0.
   Managed regression passed. Final native and ordinary process reruns are recorded
   in the integration report when complete. The first harness attempt used unsupported
   WaitForInputIdle on the dotnet console host; that harness failure was corrected
   by using the existing Window.Opened/worker notification, with no timer polling.

2. Evidence freshness, documentation correction required before final closure.
   At review time m5-evidence.json still said viewer AOT rebuild pending despite
   completed frozen-source runs. The owner was notified. Later sample shutdown
   changes require updated sample/probe/binary hashes and fresh native verification;
   earlier hashes must remain historical rather than silently relabeled as final.

3. No additional numerical defect found by source review. Copied canonicalization
   resolves an entire equal-tick group before adjacent compression. Mapped validation
   rejects malformed length/order/masks and repeats. Index queries include held start
   state and only interior transitions, preserve half-open MaxValue+1 with Int128,
   and use two partial leaves plus hierarchical unions. Mapped native reads retain a
   disposal gate and GC lifetime. These observations support the executed independent
   oracles; they are not a formal proof or a new exhaustive execution campaign.

4. Earlier accepted snap/resize issues are resolved within measured scope. Exact
   snapped ticks survive physical projection, while camera/resize changes invalidate
   stale snapped overrides. Regressions cover signed extremes and seven camera/history
   actions. Stable single-line help/status removes the observed 19 pixel resize drift;
   both real adapters settle to 800x400. Mixed-DPI resize is still unqualified.

## Requirement trace assessment

The established `docs/requirements/traceability.md` maps all five stable StrictDoc
UIDs to implementation, tests and reports. The real .sdoc export was reported passing;
Markdown trace navigation does not imply machine-checked source-line closure.

| Requirement | Evidence assessed | Disposition |
|---|---|---|
| VF-M5-STORAGE-001 | DigitalSources/MappedSource; malformed/copy/disposal tests and native-read race | Implemented; little-endian host and normal sharing contract only |
| VF-M5-LOD-001 | EnvelopeIndex; direct interval oracle at both signed extremes; seeded CsCheck and allocation control | Implemented; finite cases, source remains caller-owned |
| VF-M5-VIEW-001 | Controller/JSON; BigInteger ratio reference, pulse/geometry/history/negative and snap regressions | Implemented; fixed 32768 primitive budget and source-confined camera |
| VF-M5-DEMO-001 | Official 13-tool managed/native tests, actual resize, normal EOF, native close-during-load | Bounded verification passed after shutdown fix; broader lifecycle races unqualified |
| VF-M5-LARGE-001 | Independent 100M sequential oracle, exact queries, AOT CPU probe and both actual viewer smokes | Implemented; workload-specific measurements, no general display target qualification |

## Qualification limits that must remain visible

Reported final full suites are Windows 457 passed/0failed/0skipped with opt-ins and
Linux 454 passed/0failed/3 Windows-only skips under software Vulkan/llvmpipe/Xvfb.
Reported union coverage is Windows 2627/3575 lines(73.4%),2981/4460 branches(66.8%) and
Linux 2534/3575 lines(70.8%),2884/4460 branches(64.6%). These unions include experiments;
they are not digital-only coverage. Digital Data reports 89/89 lines,135/136 branches;
Controller 99.01% lines/90.79% branches; JSON 100%/100% in its measured scope. Sample/probe
entry points, native driver allocations and unsupported branches remain unmeasured.
Final mutation outcomes are recorded above; earlier killed/survived/timeout scopes must not be added
into a synthetic combined score. Bounded mutation, negative cases and randomized
oracles strengthen evidence without proving universal correctness.

The 100M mapped 4096-query CPU p50/p95/p99/worst is
9.9093/11.9016/13.1470/13.8853ms in the reported managed workload. Even query preparation
alone can exceed the 8.333 ms budget for 120 Hz; sparse event/hierarchy access is not free,
and sparse or unfavorable workloads may exceed that budget before geometry/GPU work.
No 120 Hz claim is justified. Whole-process 100M viewer smoke durations are not frame
latency. Queue completion is not a monitor timestamp. The unexplained 34 B/op in one
BDN in-process job and one earlier Linux allocation anomaly remain reported rather
than being explained away by later zero-allocation runs with different scope.

Known buses share outline geometry; exact values are available through inspection
and caller-formatted labels. Dense overview preserves activity/X/Z presence without
decoding every value. No VCD/FST parser, broad mixed-DPI/hardware/device-loss/endurance,
macOS or physical Linux qualification was performed. No formal Dafny proof was run.
Mapped file external modification outside the file-sharing contract is unqualified.
Native mapped validation/index construction is not promptly cancellable; shutdown
waits for it rather than claiming immediate cancellation. OS-session termination and
adversarial shutdown races beyond the bounded regression remain unqualified.
