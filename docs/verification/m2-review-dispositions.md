# M2 simulated engineering reviews

These are five independent model review perspectives, not external expert participation.
All five inspected the new source and design without performing qualification execution.
Root owns runtime evidence separately. Baseline is 2627544; new M2 files were uncommitted
at review time. Review findings are not fabricated test results.

| Perspective | Findings | Required disposition |
|---|---|---|
| Senior GPU architect | Readback timeout left shared callback pending; map failures did not latch loss; submission exceptions leaked reservations; scheduler submit-order test reversed; resize recompiled same-size pipeline | One correction wave with actual native failure/late-callback seams, reservation rollback/terminal tracking and scheduler regressions |
| High-performance .NET runtime engineer | Same reservation leak; timeout domain differed between backends; GPU getters bypassed thread owner; post-dispose accounting stale; resize destroyed old target before replacement; CPU/GPU generations differed | Shared timeout policy; common lifecycle/thread tests; target staging/rollback; device-incarnation generation convention |
| EDA/scientific visualization engineer | Fractional clip right-edge sums differed f32/f64; scheduler accepted reverse ordering; heavily clipped instances shaded their large geometry bounds; properties omitted far geometry | Portable clip arithmetic regression; early vertex bounds intersection; clipped workload and numerical boundary checks |
| Numerical correctness/verification engineer | 1e6 screen-coordinate bound did not establish AA error; camera tests used exact binary-friendly inputs; scheduler properties immediately submitted reservations | Native extreme-shape differential tests, explicit accepted range/error budget, nonbinary/ULP/overflow camera properties and simultaneous-reservation tests |
| Cross-platform desktop integration engineer | Standalone Linux graph omitted Skia native assets; timeout and owner checks differed; physical-pixel/UI separation otherwise appropriate | Explicit matching Linux runtime dependency, real Linux executable/AOT tests, common contract tests |

The desktop reviewer correctly distinguished offscreen M2 rendering from M3 composition
and interaction: no zero-copy or display latency qualification follows from these APIs.
All important findings enter a single TDD correction pass. Final source dispositions and
actual red/green/test counts belong in m2-results.md; unresolved findings must not be
quietly converted into accepted behavior.

Advisories retained for later work: bounding-box CPU reference cost for long diagonals;
opaque driver/native allocations are not measured by resource-payload counters;
native callbacks depend on the C API's cancellation/ownership guarantees; explicit
loss recreation is supported rather than automatic backend resurrection; composed
surface and adapter-for-window selection remain the existing provisional host decision.

Final disposition: all important findings were corrected in the consolidated wave;
the fresh post-fix whole-source reviewer found no remaining Important/Critical defect.
Actual native and numerical regression results are in m2-results.md. Metadata getters'
immutable cross-thread exception is now documented. Additional 5000-sample nonbinary
camera properties strengthen the earlier deterministic regression.

Deferred minor: the CLI ignores surplus positional arguments beyond four numeric values.
Qualification limitation retained explicitly: injected map timeout/failure handling does
not establish actual driver timeout duration, a native failing map status, or universal
post-disposal native-memory reclamation. These are not silently claimed as executed.
