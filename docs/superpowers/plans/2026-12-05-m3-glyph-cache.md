# M3 bounded glyph cache implementation plan

> For agentic workers: use superpowers:subagent-driven-development for independent implementations and review.

Goal: deterministic font-backed cached text in the public viewport, with bounded
CPU ownership and explicit remaining GPU atlas gates.
Architecture: fixed append-only alpha cells in UI-independent Text; existing Avalonia
shaping/raster and retained immutable Skia images; control leases each publication.
Tech stack: existing .NET10/Avalonia11.3.23/Skia2.88.9/xUnit/CsCheck/Coverlet/Stryker.
Spec: ../specs/2026-12-05-m3-glyph-cache.md (exact public interfaces and limits).

- [x] Root: acquire exact unmodified licensed font/notice, record provenance.
- [x] Core worker: Text/GlyphAtlas + independent GlyphTests CPU tests; red/green, bounds, properties, allocations.
- [x] Adapter worker: AvaloniaGlyphCache/SkiaTextFrame + native tests; public font/shaping APIs and retained resources.
- [x] Root: solution/project references, viewport/sample publication, benchmarks, StrictDoc.
- [x] Independent review and fixes; coverage/mutation, Windows/Linux/AOT/native capture.
- [x] Evidence, reproduction, traceability, small local verified commits; no push/CI dispatch.

Review focus: forged entry aliasing; capacity failure changing published text; disposed
provider with live compositor readers; fractional placement mistaken for exact host
fidelity; missing glyph fallback varying across machines. Tests belong to the owning
task. Root owns shared project files/solution and integration; workers own only their
assigned C# and tests. Preserve baseline evidence and canonical normal locks.

Ruling: append-only admission instead of eviction — removes reuse races before GPU
completion ownership exists — costs explicit capacity failure and later eviction work.
Ruling: pinned LGC face with explicit missing outcomes — deterministic engineering
labels first — other scripts need separately licensed/qualified faces.
Ruling: pure cache tests live in tests/ViewportForge.GlyphTests, referencing only Text,
so CPU red/green does not depend on native adapter compilation. Native TextTests own
one initialized dispatcher process; no per-test native app startup.

Completed bounded CPU/native slice; GPU atlas remains open. See m3-glyph-results.md for exact verification scope and limitations.
