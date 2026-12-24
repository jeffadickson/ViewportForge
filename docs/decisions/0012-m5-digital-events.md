# ADR0012 — Integer-time digital events

Status: accepted for the bounded M5 slice, 2026-12-06.

Digital signals require exact event times and four-state bus values. Reusing the analog
double-offset representation would lose distinct ticks across the full signed range.
Reuse the existing Data/Waveforms library boundaries, typed viewport operations,
Skia/WebGPU hosts, glyph rendering and official-SDK MCP transport. Do not add a file
parser, allocator, renderer or GPU compute dependency for this slice.

Use canonical 32-byte events: signed Int64 tick and three UInt64 masks. Zero is
implicit. Copied sources canonicalize equal ticks and adjacent states; mapped sources
reject noncanonical input. Inclusive source extent is explicit in the library.
The raw sample file ends at its final event because it carries no extent metadata.

Use 64-event OR-summary leaves and an immutable tree. Include the held start value
and count transitions strictly inside each interval. Use Int128 interval ends and
cursor deltas. Queries borrow the source; callers retain ownership. Mapped reads
and disposal are synchronized. Mapping is not a promise of low process residency.

Keep camera calculations integer-based; pointer input has an explicit 1/1024-pixel
quantization. Preserve a snapped event tick independently of its approximate screen
position. Clip relative coordinates before conversion to shader floats. Detailed
edges and conservative per-bin activity share the existing bounded primitive path.
The camera is constrained to source extent in this implementation.

No digital compute shader is justified by the present workload. Measured 100M
mapped CPU query p50 was 9.9093 ms for 4096 queries; that excludes geometry and GPU.
See m5-large-data-results.md for distributions and AOT measurements. The 120 Hz
and input-to-display targets remain unqualified. Native-child composition retains
the platform and overlay limitations documented in previous decisions.

Alternatives: adopt a complete waveform application, integrate an existing format
reader, or reuse analog storage. Existing applications are valuable format/research
references but do not supply the reusable .NET viewport contract. Format readers
remain future adapters; no VCD/FST compatibility is claimed. See research/m5-digital.md.
