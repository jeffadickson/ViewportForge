# Five simulated design review passes

These are simulated engineering perspectives, not external experts. Five independent reviewer contexts covered the requested perspectives; supplementary
follow-up passes and a fresh whole-branch review were also performed. Reviewers ran
no additional tests. Findings are source inspection.
The architecture is not finalized. Line references may shift after formatting.

| Pass | Findings | Disposition |
|---|---|---|
| 1. GPU architect | Surface acquisition status ignored; fixed format assumptions; finalizer ownership; validation limited to initialization; procedural workload excludes uploads; UI timer not 120 Hz; GPU pixels unverified. | Acquisition now fails explicitly on unsuccessful status; render validation scope checked at disposal; independent GPU/reference readback added. Capability negotiation, recovery and raw deterministic ownership remain open blockers. |
| 2. .NET runtime | Constructor failure leaks/finalizer resources; unbounded synchronous waits; calling-thread allocation scope; adapter allocations differ; AOT not then run. | Completion waits limited to 10 seconds; unexpected exceptions retain full context. Managed API disqualified for production ownership. AOT published and executed. Background/native allocation and endurance remain open. |
| 3. EDA/scientific | Procedural stripes omit real data; duplicated CPU/WGSL needs differential evidence; precision criteria incomplete; waveform requirements sparse; no interaction contention load. | GPU readback check added; design terminology corrected. Add stable waveform/concurrency requirements and roadmap gates. No engineering precision or scalability closure claimed. |
| 4. Numerical/verification | Whole-assembly coverage low; workload-only mutation scope; full-grid oracle misses transposition; randomized validation is narrower than parser fuzz; fault context lost. | Oracle changed to partial 129-instance workload; exact scope/counts reported; full exception diagnostics. CLI malformed subprocess checks added to verification commands. Precision tests await M2. |
| 5. Desktop integration | HWND-only presentation; platform guard after P/Invoke; composition absent; GPU input routing absent; DPI/multi-window/hybrid adapter assumptions; dimensions ignored; duration semantics misleading. | Guard moved before Windows P/Invoke; dimensions passed into Avalonia; help distinguishes native duration. Manifest fixed actual child creation failure. Cross-platform/input/composition/DPI-transition qualification remains open. |

Remaining high risks are tracked in roadmap.md. The safe wrapper lifetime issue is
an observed incompatibility with the mission, not a recommendation to hand-release
wrapper-owned handles. M2 must not begin by freezing these experimental contracts.
## Final source review and observed shutdown correction
A fresh simulated code reviewer found missing provenance inputs and post-run-only
hashing. QualificationRunner now hashes source/build/native manifest/workflow inputs
before execution and rejects changes detected afterward. Avalonia's process exit
code is preserved. Smoke runs establish process survival, render submission and
resize calls, not screenshot or input-latency qualification.

The added frame diagnostic exposed that host destruction was not invoked on normal
application shutdown. Commit 94c4af5 stops the renderer from Window.Closing before
the parent HWND disappears; a focused smoke run recorded 99 submitted frames and
explicit stop, and the subsequent final campaign recorded the same stop path.
This correction does not make the binding's finalizer-owned handles deterministic.

## Independent final numerical and desktop confirmations
Two fresh reviewer contexts independently formed numerical and desktop findings
without consulting earlier dispositions. Neither found an additional blocker to
this bounded feasibility handoff. Numerical follow-up: add final-row/high-index and
fractional-edge reference cases before broad shader equivalence claims; specify
raster sampling/edge/color conventions in future acceptance requirements. Existing
129-instance oracle remains deliberately narrow.

Desktop follow-up: smoke PASS currently checks process exit, not assertions on
positive frame counts or continued rendering after resize. Current evidence reads
and reports those logged observations; future regression qualification must assert
them. Closing is cancellable: stopping the renderer there would leave a cancelled
close blank if cancellation subscribers were later added. No current subscriber
cancels; lifecycle/cancellation support must address this before adapter reuse.
Ignored GetClientRect failures, UI-thread waits, frame pacing and input remain open.