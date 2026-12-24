# M5 reuse assessment — 2026-12-06

Required outcome: a reusable .NET digital-data/controller slice with exact signed
ticks, four-state buses, native Skia/WebGPU presentation and shared automation.
Acceptance is specified in m5.sdoc; release and broad hardware qualification remain M7.

Current primary sources checked during design:

- [Surfer documentation](https://docs.surfer-project.org/book/) describes VCD/FST/GHW/FTR
  support. [Surfer](https://surfer-project.org/) identifies the application as EUPL-1.2;
  the website license is separate. It is an existing complete viewer, not an in-process
  .NET backend contract. No source or assets were copied and no Surfer version was
  installed or qualified in this trial.
- [GTKWave sample and format tooling](https://gtkwave.github.io/gtkwave/quickstart/sample.html)
  provides an established interchange path. No GTKWave parser integration or runtime
  compatibility was executed here. Actual parser/API/version qualification is deferred
  until a consumer supplies its required simulation format.

The bounded decision is to reuse this checkout's already qualified native hosts,
primitive renderer, glyph cache and command transport, and implement only domain
event semantics plus the adapter. There is no added package dependency. This is not
a claim that custom storage is preferable for every application: users needing only
an existing waveform viewer should evaluate the established applications first.

The executable proof uses independent canonical-file decoding at 100M transitions,
native presentation and official-SDK command invocation. It does not qualify VCD,
FST, GHW, FTR or commercial simulator interoperability. See ADR0012 and verification/
m5-large-data-results.md for measured limits and remaining gaps.
