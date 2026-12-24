# Recommended production architecture — provisional

M2 continuation: public offscreen Core/Rendering/WebGPU/Reference/Skia libraries now
implement the foundation under ADR0007. The historical proposal below is retained;
it is not a claim that M3 hosting/text/interaction or M7 platform qualification is done.
See verification/m2-results.md for the bounded M2 acceptance and actual evidence.

This is the M0 recommendation, not an implementation description. The M1 experiments
have not retired ownership/composition risks. Freeze M2 contracts only after those
gates pass. Reuse the existing host, graphics runtime, shaping and .NET memory/queue
facilities rather than creating another UI framework, allocator or font engine.

```mermaid
flowchart LR
  Data[Backend-independent engineering blocks] --> Query[Spatial and time queries / LOD]
  Query --> Camera[Double / integer camera rebasing]
  Camera --> Batch[Contiguous visible instance batches]
  Batch --> Backend[WebGPU candidate / Skia fallback / reference]
  Owner[Render-owned resources and completion tracking] --> Backend
  Backend --> Surface[Native surface or imported GPU texture]
  Surface --> Host[Avalonia adapter]
  Shape[Established text shaping] --> Atlas[Bounded glyph cache and atlas]
  Atlas --> Backend
  Query --> Hit[CPU hit testing]
  Host --> Command[Typed interaction commands]
  Hit --> Command
  Command --> State[Deterministic application state]
  State --> Camera
```

## Responsibilities and contracts to qualify

| Concern | Proposed boundary and invariants |
|---|---|
| Engineering model | Analog sample blocks, digital events/buses and schematic instances retain domain units, unknown values and provenance. No Avalonia, texture or GPU-device references. Storage supports immutable published blocks and backend-independent queries. |
| Visibility and LOD | Query by visible world/time interval and screen error budget. Analog min/max hierarchies preserve extrema; digital interval semantics preserve X/Z and transition ordering. Work should depend primarily on visible detail, not total history. Spatial/tree libraries must be evaluated before custom indexing. |
| Coordinate transforms | Doubles for world space, integer timestamps through checked subtraction. Define world/DIP/physical-pixel conventions and representability/error budgets before the API. Rebase before f32 upload; optionally high/low split only when measured errors require it. CPU hit tests use the same transform snapshot. |
| Command generation | Value types and contiguous spans produce large instance/material/clip batches. Avoid per-primitive objects, callbacks or interface dispatch. Backend dispatch is a coarse frame/batch boundary. Preserve drawing order where blending requires it. |
| Resource ownership | One render owner creates/reuses resources; generation-tagged handles prevent stale device references. Track submitted/completed work and retire resources after their final use. Persistent buffers/atlases and bounded staging rings replace per-frame creation. Capacity and full/backpressure behavior are explicit. |
| Rendering backend | WebGPU remains leading candidate for explicit render/compute access. Raw handle API must prove balanced ownership and failure cleanup. Skia supplies a useful real baseline/fallback. The reference path defines supported pixel/coverage semantics; current integer oracle is only a small precursor. |
| Native surface adapter | Own swapchain presentation or import external texture/semaphore handles. Match compositor/producer adapters and negotiate format, alpha, origin and synchronization. Handle zero-size/minimize, resize, clipping and device generation changes. No normal framebuffer readback. |
| Interaction | Thin UI routes input into shared typed operations, used by CLI/MCP too. Validation and structured errors do not open dialogs in automation. CPU spatial/time queries are the initial picking candidate; GPU picking is a measured optional path. Preparation cannot hold the state lock or block input. |
| Text | Reuse established shaping/rasterization through host/Skia/HarfBuzz/FreeType as required. Bounded glyph atlas entries carry font/DPI/render-mode keys and completion-safe lifetime. Numeric axes still require documented Unicode, fallback and clipping behavior. |

## Memory and concurrency policies

- Use ArrayPool/MemoryPool, Span/ReadOnlySpan, unmanaged instance structs and explicit
  owners before considering custom allocation. Published data cannot retain borrowed
  spans after their owner releases storage. Define managed/native/GPU budgets per
  component; do not impose global process-tree memory limits.
- Preparation uses bounded System.Threading.Channels with explicit waiting/backpressure.
  Coalesce camera wakeups only when consumers reread authoritative state; never drop
  accepted simulation blocks. Durable jobs require persistence separate from notifications.
- Publish immutable data/camera generations. Cancel obsolete preparation and discard
  stale completions. Keep fair asynchronous consumers and observe losing waits.
- Render thread owns GPU objects. CPU staging and frames in flight have measured fixed
  capacities; the capacity is not selected from this spike. Completion serials/fences
  gate reuse and deferred destruction. No UI state lock spans driver/network work.
- Device loss invalidates an entire resource generation while preserving engineering
  data and user state. Recreate the backend/adapter explicitly or return structured
  failure. Cancellation/shutdown must stop producers, observe in-flight work and release
  resources in ownership order. The current wrapper trial does not qualify this policy.
- Resize is a render-owner request, not a ten-second UI-thread wait. Retain valid prior
  state until a replacement target is ready; zero-size surfaces suspend presentation.
  Multiple windows/adapters need separate owner/context state and a documented sharing policy.

## Rendering direction after M1

Expand thick lines into triangles/instances in shaders; evaluate analytic coverage and
signed-distance approaches against the reference semantics. Native line primitives
are not a portability/quality baseline. Keep symbol instances persistent, grids
procedural, and heatmap/text updates incremental. Benchmark actual visible uploaded
geometry, blending, clipping and glyph pressure before claiming batch scalability.

Normal entry-point qualification must include input and concurrent streaming/preparation,
not just offscreen draw loops. Instrument raw frame timelines, transfer volume,
completion/presentation, allocation domains and cache budgets. Current procedural
rectangles omit those costs. No production performance objective is closed.

## Reuse decision gates

For an ordinary plotting consumer, first evaluate ScottPlot/OxyPlot/LiveCharts2 or
commercial scientific charting rather than replacing their chart features. For the
framework-specific gaps, qualify a small adapter over maintained native graphics,
not an entire new graphics engine. Revisit build-versus-reuse if custom infrastructure
grows. The weighted matrix is a conditional prioritization, not a completed selection.
