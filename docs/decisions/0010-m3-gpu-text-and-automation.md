# ADR0010 — Complete the bounded interactive viewport

Date: 2026-12-05. Status: accepted; bounded M3 complete. Executed verification is recorded in m3-completion-results.md.

The original M3 deliverables require an integrated viewport, shaped text/atlas, grid/axes,
selection/hit testing, gallery and instrumentation. Earlier slices established components
but did not finish that integration. Reuse the approved raw WebGPU foundation and pinned
Avalonia shaping/raster APIs rather than introducing a second font stack or renderer.

## Decisions

Keep Interaction independent of UI/backend packages. Add box/toggle selection, box zoom,
snapping and cursor commands to the stable registry. Copy at most 4096 rectangle records;
use fixed selection bitsets and 32-entry history. Linear hit queries are bounded at this
scene size. M6 will evaluate hierarchical indexing for the million-primitive requirement.
The compositor pool grows to three 32768-primitive slots to admit all selection outlines.

Publish immutable CPU glyph atlas snapshots and 64-byte instances. The WebGPU backend
owns a persistent 1024-square R8 atlas, three frame regions in persistent instance buffers and explicit ordered
draw ranges. Append-only cells are never overwritten; no eviction protocol is needed in
v1. Capacity failures are explicit. Replacement waits for pending work; backend recreation
uploads a fresh snapshot. Shader clipping retains original mask UVs. Coordinates are
physical, camera-relative; absolute world doubles never become shader floats directly.

Reuse the existing Windows HWND native-child route for the public GPU host. GPU blitting
from the offscreen target to a negotiated surface avoids CPU readback, but is a GPU copy,
not zero-copy. Keep Skia on other platforms. Native child clipping/overlay and focus
constraints remain documented, and texture-composed/native Wayland/macOS integration is
not qualified by this host. Do not freeze the final cross-platform surface API from this
Windows implementation alone.

Use official ModelContextProtocol.Core 2.4.1 (MIT), current release verified 2026-12-05,
in a separate optional Automation library. The SDK implements protocol negotiation and
legacy/current client behavior. Its public stream transport has an unbounded receive
channel, so a small framing ITransport adapter enforces 32 pending requests through
response flush, 32/64KiB lines and depth16. It does not implement a competing MCP protocol.
The gallery supplies owner-thread dispatch to the same command validation/handlers.

## Consequences and boundaries

Font coverage remains pinned monochrome engineering Latin/Greek/Cyrillic, with explicit
missing-glyph/fallback rejection; complete Unicode/font discovery/color glyphs are future
text work. Preparation can allocate and execute shaping on the UI owner; warm masks and
GPU resources are reused. Only measured hot-path zero allocations may be claimed.
Performance instrumentation reports encode/submit/queue completion separately from
presentation; no input-to-display or 120Hz acceptance is inferred. M4–M7 retain large
waveform datasets, hierarchical CAD, broad hardware/platform/endurance and release gates.

## Sources and alternatives

- [Official MCP C# SDK v2.4.1](https://github.com/modelcontextprotocol/csharp-sdk/releases/tag/v2.4.1)
- [SDK stream transport source](https://github.com/modelcontextprotocol/csharp-sdk/blob/v2.4.1/src/ModelContextProtocol.Core/Transport/TransportBase.cs)
- [MCP current specification](https://modelcontextprotocol.io/specification/2026-07-28)
- ADR0007–0009 retain backend/font reuse and licensing evidence.

A hand-written JSON-RPC protocol was rejected because current and legacy MCP lifecycle
semantics differ. Unbounded SDK stream transport was rejected for the UI backpressure
requirement. A GPU eviction allocator and new font shaper were rejected as unnecessary
for the bounded M3 workload; neither is implicitly claimed implemented.
