# M3 completion implementation plan

> For agentic workers: use superpowers:subagent-driven-development; complete all tasks and integration without stopping at a slice.

Goal: finish original bounded M3 acceptance with GPU text, shared interactions/commands,
working desktop demonstration and measured evidence. Preserve M2 contracts.
Spec: ../specs/2026-12-05-m3-completion.md (exact interfaces and limits).
Tech: pinned .NET10, raw WebGPUSharp0.5.8, Avalonia11.3.23, Skia2.88.9, existing test tools.

- [ ] GPU worker: immutable mask snapshot, glyph wire/range contracts, WebGPU texture/pipeline, differential/lifetime tests.
- [ ] Interaction worker: bounded selection/history/cursor/box operations, typed JSON command adapter and tests.
- [ ] Root: shape/export bridge, desktop input/labels, GPU normal entry, MCP transport and capability research.
- [ ] Integrate and qualify normal entry, native surfaces where available, performance counters and examples.
- [ ] Independent reviews, StrictDoc traceability, coverage/properties/mutation, Windows/Linux/AOT and actual visuals.
- [ ] Close bounded M3 requirements only with executed evidence; record M7/platform limits and commit locally.

Ownership: workers own their listed library files and tests; root owns shared solution,
project references outside worker libraries, sample/desktop integration and documentation.
Use separate E: output directories for parallel builds; native Linux builds on native
storage. No generated binaries, bulk reports or machine paths in Git.

Review focus: atlas replacement while work is pending; caller mutation of snapshots;
geometry/text ordering; selection history after malformed commands; MCP execution on
wrong thread. Each owning task supplies the negative test. Use built-in collections,
existing allocator/queue facilities and no new shaper. Considered proof candidate is
range/index arithmetic; use bounded arithmetic/property tests without claiming proof.

Ruling: keep append-only cells for M3 — removes eviction races with explicit capacity
outcomes — costs bounded exhaustion rather than automatic LRU. Do not silently widen
acceptance to all fonts, hardware or display latency.
