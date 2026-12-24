# ADR0011 — Exact CPU analog hierarchy with an independent compute experiment

Date: 2026-12-05. Status: accepted for bounded M4 implementation; qualification
is recorded separately in the M4 results and StrictDoc baseline.

## Decision and reuse

Keep immutable engineering storage in `ViewportForge.Data`, independent of graphics
and Avalonia. Reuse BCL `MemoryMappedFile`, `System.Numerics.Vector<double>` and
bounded `System.Threading.Channels`. Reuse the existing M2 renderer, M3 text/hosts,
typed commands and official MCP SDK. Generalize their frame boundary through
`IViewportFrameSource`, preserving rectangle-controller overloads for existing callers.
`ViewportForge.Waveforms` owns waveform commands/geometry; it has no UI/backend packages.

Use exact 64-sample min/max/unknown leaves and binary parent summaries. Query only
two partial leaves plus aligned subtrees. Pixel-time ranges are converted to source
index bounds; no absolute engineering coordinates enter float primitive records.
Unknown samples break detailed lines. Overview bars are ranges, with explicit unknown
presence markers, and cannot claim connectivity inside a bin.

Copied nonuniform offsets preserve duplicates. Mapped input is a deliberately narrow
values-only little-endian f64 format, with uniform timing supplied explicitly. This is
not a simulation-file parser or a portable interchange format. Mapping scans for infinity
before publication; the cost is measured. File contents must remain immutable while used.

Streaming uses bounded admission and immutable managed blocks. It rebuilds top-level
metadata per append without rereading old raw blocks. Explicit retained-block and
sample budgets bound metadata growth. Consumers own snapshots and must release them;
retaining arbitrary historical snapshots can retain additional metadata. Append is not
allocation-free, and this is not a fixed-memory rolling acquisition buffer.

## Alternatives and evidence

ScottPlot Signal/SignalConst/SignalXY are serious consumer alternatives for applications
needing plotting rather than a reusable GPU engineering subsystem. Their documented
fast uniform/nonuniform paths do not by themselves establish this library's exact
arbitrary-range unknown-count, explicit ownership or shared backend/MCP contracts.
See `research/m4-analog-reuse.md`; no claim of benchmarking or disqualifying ScottPlot.

The existing experimental hierarchy was a bounded useful prototype. Production code
adds immutable source contracts, mapped bulk reads, SIMD build, exact integer partitions,
explicit streaming limits and independent verification; libraries do not depend on it.

The WebGPU experiment is f32 and independently bounded. On the tested Intel UHD630,
full upload/compute/readback was slower than CPU SIMD at all three measured sizes.
Resident-only measurements are different work. Keep CPU reduction as the default;
do not convert scientific f64 sources to f32 or upload the whole source per frame.
Integer-key WGSL extrema preserve float32 subnormals despite arithmetic flushing.

## Consequences and limits

100M f64 samples require 800MB raw payload plus approximately75MB summary payload.
Mapped residency/native overhead, retained snapshots and UI allocations are additional.
Viewport preparation scales with physical width and hierarchy depth, not with a full
raw scan. This is an algorithmic bound, not proof of120Hz under arbitrary contention.
Very small ranges around large relative offsets remain constrained by binary64 ULPs;
unrepresentable camera extents fail atomically. Origin is displayed separately.

Windows physical-GPU qualification and Windows Native AOT are available locally.
Linux source portability/CI definitions are retained; current WSL service failure and
macOS absence prevent new desktop qualification there. Broad hardware, live DPI,
endurance, display latency and release packaging remain M7.
