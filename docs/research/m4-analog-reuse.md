# M4 reuse and experiment assessment

Checked 2026-12-05 using primary documentation and the pinned checkout. This supplements
the original survey; it does not select a new graphics binding or plotting dependency.

| Candidate | Evidence and fit | Decision |
|---|---|---|
| ScottPlot5 Signal/SignalConst | Existing high-performance uniform plotting; SignalConst targets large immutable data. Cookbook documents SignalXY for ascending nonuniform X. MIT; .NET rendering integration differs from this shared explicit GPU ownership contract. | Strong alternative for a downstream plotting application; no package added or comparative benchmark run. |
| ScottPlot gaps | FAQ documents gap support distinctions; a drawing API is not evidence of exact arbitrary-range unknown counts and retained source ownership. | Preserve explicit NaN metadata/breaks in the domain library. |
| .NET10 MemoryMappedFile | Existing OS-backed read-only mapping, SafeHandle pointer lifetime; exact file validation and synchronized native borrows are integration responsibilities. | Reuse directly; no allocator/cache dependency. |
| .NET10 Channels | Bounded admission with one asynchronous consumer; producer reservations also bound copied active blocks. | Reuse directly with explicit outcomes and commit acknowledgments. |
| Existing ViewportForge experimental envelope | Source inspection established exact extrema semantics worth retaining, but it lacked production source/streaming/mapped contracts. | Independent library implementation plus differential analytical scans. |
| Existing M2/M3 renderer, text, adapters and MCP2.4.1 | Working pinned packages/locks and prior qualification. | Reuse, generalizing only the typed frame-source boundary. |
| Raw WebGPU/Dawn compute via pinned WebGPUSharp0.5.8 | Existing raw-handle completion/lifetime code; compute APIs executed in ReductionProbe. | Independent experiment; no default f64 conversion or whole-dataset upload. |

Sources:

- [ScottPlot SignalXY cookbook](https://scottplot.net/cookbook/5/SignalXY/)
- [ScottPlot data gaps](https://scottplot.net/faq/data-gaps/)
- [Microsoft memory-mapped files](https://learn.microsoft.com/dotnet/standard/io/memory-mapped-files)
- [Microsoft Channels](https://learn.microsoft.com/dotnet/core/extensions/channels)

Production dependencies remain pinned in project lock files; Data adds no NuGet
dependency. A current ScottPlot binary/version was not installed or performance-qualified,
so this assessment is a capability/reuse decision rather than a vendor comparison.
No external scientific plotting library was replaced or migrated. The user's explicit
decision to develop the subsystem remains the reason to pursue its shared GPU contracts.

The bounded experiment compares f32 CPU direct scans against equivalent f32 GPU work.
The production hierarchy stores f64 and queries summaries; cross-table ratios would be
misleading. Full transfer and resident timings must remain separate. See ReductionProbe's
frozen source hashes, raw percentile report and verification record.
