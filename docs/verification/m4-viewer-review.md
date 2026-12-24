# M4 native viewer integration review

This is a **simulated Codex engineering review**, not a review by external experts.
It addresses VF-M4-VIEW-001, VF-M4-DEMO-001 and the viewer portion of
VF-M4-LARGE-001. Source/numerical qualification is recorded separately.

## Findings and dispositions

- **Loaded-frame identity:** an earlier empty render cannot admit MCP. Publication
  records its controller revision and frame counters. Skia readiness requires a
  native-canvas drawn revision at least that publication revision; GPU readiness
  requires a new submission and completion of all current render submissions.
  Physical extents must also match real layout. These are rendering fences, not
  monitor timestamps.
- **Retirement:** source replacement and every controller query are UI-owned.
  Compositor operations retain immutable prepared geometry/text, never the mapped
  source. An atomic pending-publication transfer lets cancellation dispose an
  unclaimed source without invalidating a published reader. Dispatcher waits honor
  cancellation; closing observes worker tasks without blocking the owner.
- **Progress notifications:** renderer notifications are attachment-scoped and
  posted outside rendering. Skia progress does not itself invalidate visuals, and
  the sample gates status updates to avoid a changing draw-counter feedback loop.
- **Failure evidence:** expected malformed startup options now return usage exit 2
  with stderr only. A retained failure flag prevents Avalonia shutdown from masking
  acquisition/render failures with exit 0. An infinity-containing mapped fixture
  exercised data-failure exit 1.
- **Time metadata:** values-only mapped files do not contain timing. Explicit
  `--interval`/`--origin` options feed every source; defaults and the 100M fixture's
  1e-6/1e12 interpretation are documented in the sample README. Labels and structured
  results preserve separate double origins/offsets and explicit null unknown values.
- **Shared commands:** thirteen waveform tool names use the shared closed argument
  parser and typed controller commands. Tests/probes cover selected intervals,
  unknown inspection, malformed-input atomicity, history, fit/follow and native resize.

## Evidence and remaining scope

The frozen Automation suite passed 40/40 tests. Its official SDK boundary tests
accept exactly 64 tools, names of length 1 and 64, exactly 32768 definition bytes
and nesting depth 16, and reject independently malformed/deep schemas before any
transport read. The whole-host mutation run reported 40 assertion kills, 34
survivors, 51 timeouts and one uncovered mutant (72.22% tool score); timeouts are
not represented as assertion kills. A mistaken line-number filter produced zero
testable mutants and no score; its report is retained as a failed attempt.
The corrected focused campaign tested 85 mutants: 61 assertion kills, 16 timeouts and eight survivors (90.59%). Seven survivors erased diagnostic strings; the remaining object-recursion depth decrement exposed a missing all-object fixture. After adding that fixture, a separate single-expression campaign killed the one depth mutant with zero timeouts. These are distinct scopes; no combined score is inferred. The 85-mutant campaign uses character offsets 4299..7893, matching the
[official Stryker span contract](https://stryker-mutator.io/docs/stryker-net/configuration/).

Actual visible Windows Skia, integrated D3D12 GPU, streaming and mapped-100M
processes were exercised. External official SDK probes exercised managed and
native-AOT processes on both renderer paths and checked clean EOF shutdown.
Pre-final-Fit AOT results remain historical; the final boundary-patched binary's
publish/runtime/capture evidence is recorded in the run's final viewer JSON.

Run artifacts are under
`E:/Artifacts/ViewportForge/windows-x64/m4-20261205-113157/viewer`.
The sample README provides reproducible commands. No physical Linux/macOS,
120 Hz, monitor-presentation timing or input-to-display latency qualification is
inferred. The sample GUI is not coverage-instrumented; domain and SDK suites plus
visible process probes cover the stated boundaries. Local publish artifacts are
not asserted to be a license-complete redistributable release; native/font notices
remain subject to the repository's distribution policy.
