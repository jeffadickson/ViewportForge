# ADR-0006: Bound experimental waveform publication and separate overlays

Status: Accepted for the experimental slice, 2026-12-04. Production contracts remain open.

The normal cursor input path rebuilt a visible waveform envelope and uploaded all
instances, even though its data and camera did not change. It also copied a fresh
geometry array for each Skia draw operation. Camera input bursts repeated preparation
before a frame could consume it. These costs are unnecessary for inspection cursors.

Keep typed commands immediate and deterministic, but prepare derived geometry at the
next frame boundary. Publish data and overlays with independent revisions. The native
adapter uses two disjoint ranges in the existing persistent vertex buffer: data starts
at zero, and at most two overlay instances start at 8192. Two batched draw calls skip
the unused gap; cursor publication uploads 16 or 32 bytes and no waveform data.

Use three fixed slots rented once from a private BCL ArrayPool. The documented
[ArrayPool.Create bounds](https://learn.microsoft.com/en-us/dotnet/api/system.buffers.arraypool-1.create?view=net-10.0)
limit cached arrays, so explicit slot admission additionally bounds outstanding rents.
This reuse avoids another allocator dependency. The writable spans provide 393216 bytes
of usable instance capacity, excluding any pool over-rent and array/pool/slot headers. The scene holds
one producer reference; immutable Skia operations retain a published slot and copy
only two overlay values. Retired slots return only when their last borrower releases.

One UI-thread producer owns commands, acquisition, publication and scene disposal.
Consumers may release from another thread. This is not a concurrent general-purpose
pool. If all slots are borrowed, preserve the previous complete frame and retry the
latest authoritative camera after a release notification. No queue of obsolete
camera work is required. Coalesce invalidation notifications and status publication;
Avalonia forbids synchronously invalidating the status TextBlock during a render pass.

The bounded tests challenge saturation, delayed retirement, retained-frame pixels,
release/disposal races, malformed commands and randomized camera bursts. Native tests
compare two disjoint ranges with the independent raster oracle. Results and limitations
belong in [frame-preparation-results](../verification/frame-preparation-results.md).

This step does not establish GPU frames-in-flight ownership, device-loss recovery,
zero allocations, high-refresh pacing, full command/MCP coverage, streaming storage,
or completion of M2/M3. Status strings, draw-operation objects and Skia paint still
allocate. The provisional composed-surface decision in ADR-0005 is unchanged.
