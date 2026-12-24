# ADR-0005: Continue WebGPU with a platform composition adapter and bounded engineering slice

Status: Accepted for evaluation direction, 2026-12-03; production contracts provisional.

The user approved a focused composition experiment followed by a small M2/M3 vertical
slice to judge the architecture without completing both milestones. M1's remaining
Windows producer-bridge question is now answered by execution: the pinned Dawn DLL
matches a release with its exact header; a small extension bridge imports a keyed-mutex
NT texture on the compositor's LUID and feeds awaited Avalonia surface updates.

Continue WebGPU as the leading engineering backend candidate, isolate native sharing
inside platform adapters, and retain Skia as a baseline/fallback. Prefer composed surfaces
where Avalonia overlays/clipping are needed and the measured snapshot-copy path is
acceptable. Native children remain an available fallback with documented scene limits.
Do not require zero GPU copies as a conclusion of this trial: the pinned consumer copies
and allocates a GPU snapshot per update. No normal framebuffer transfer to the CPU occurs.
The current data does not establish end-to-end120Hz/under20ms performance or isolate copy cost.

Keep exact waveform storage/visible selection and relative-double camera transforms
independent of Avalonia/backend packages. The executed slice supports further M2/M3 work:
coarse hierarchy payload is approximately8.75bytes/sample; bounded exact visible queries
outperform a matching full scan at10M in this ShortRun. Initialization remains O(N),
UI copies/allocations are additional, and this is not arbitrary-size responsiveness.
Skia render publication must snapshot scene data rather than share a mutable UI array.

Do not promote the experimental namespaces into production Core unchanged. Remaining
M2 work includes stable frame/resource contracts, precision range definitions and
reference/AA primitives; remaining M3 includes selection/hit-testing, production text,
full command/MCP/undo coverage and latency qualification. Streaming/nonuniform/digital
storage and full waveform interaction remain later milestones. Match future bindings
and native runtimes explicitly; do not assume Dawn/wgpu-native ABI interchangeability.

Before production commitment, qualify Linux/macOS composition or choose explicit fallback
policy; resolve SharpGen trim warnings in the optional Vortice native resource binding;
profile GPU snapshot-copy/memory churn and input-to-display timing; implement bounded
loss/cancellation/retirement behavior and endurance; complete notice/runtime provenance
for distribution. The bridge currently relies on Dawn-specific extension ABI, one
sequential raw probe, one shared image and Windows x64 execution. Source inspection
and software Linux runs cannot close those hardware/platform gates.

Evidence: decision-results.md; decision-reproduction.md; dawn-shared-bridge.json;
VF-COMPOSE-001, VF-ENVELOPE-001, VF-CAMERA-SLICE-001, VF-INTERACT-SLICE-001.

4K follow-up: `dotnet run --project experiments/CompositionProbe -c Release -- --webgpu --4k --smoke`
(or the published CompositionProbe.exe with the same flags) forces a3840x2160 shared
producer image scaled into the actual control. It does not require or qualify a4K display.
JIT and AOT executions passed, but startup-inclusive producer p95 exceeded8.33ms. The
composed path remains provisional for120Hz; a GPU copy/cadence profile and overlapped
frame ownership are needed. This is a functional-feasibility direction, not acceptance
of the current serialized snapshot implementation as the high-refresh production host.
