# Approved composition and engineering decision experiment

The user accepted the recommendation to resolve composition feasibility and implement
a small representative M2/M3 vertical slice before judging the architecture. This is
not authorization to prematurely fill out all milestones or freeze a production API.

Reuse: retain Avalonia11.3.23 compositor, the pinned WebGPUSharp0.5.8 raw path and Skia
baseline. Use maintained MIT Vortice.Direct3D11 bindings for native resource creation
rather than another COM wrapper. Custom Dawn extension glue is narrowly required because
the managed binding omits the matched native API; pin exact header/runtime identity.
Use existing BCL memory/Span facilities and immutable raw data; custom exact envelope
semantics isolate engineering unknown/interval behavior from render-backend libraries.
The shared GUI catalog was consulted in M1; these remain internal experimental adapters.

Approaches compared: native child (already working, restricted scene integration),
Avalonia imported texture (tested here, one source-visible GPU snapshot copy), Skia
baseline (well-integrated comparison). The focused Windows trial selects a DXGI adapter
from the actual compositor LUID, creates one bounded keyed-mutex NT texture, imports it
into DawnD3D11 on the same LUID, renders, ends access, awaits consumer completion, and
releases only after consumer retirement. The D3D11-only producer remains an independent
consumer-path baseline. Invalid LUID and wrong mutex key challenge assumed safety.

The vertical slice uses1M samples by default, configurable up to10M without claiming
100M qualification. A64-sample leaf hierarchy reduces exact min/max/unknown summaries
into bounded caller-owned bins. Double world coordinates at1e12 seconds with .001-second
sample spacing remain double until normalized camera-relative GPU conversion. Typed
pan/zoom/cursor commands share adapters; Skia snapshots geometry for its compositor
thread. Retain spikes; never replace NaN gaps with zero or join known lines across bins.

Acceptance: real composed updates, resize and cleanup; explicit runtime/header/adapter
identity; no normal CPU framebuffer readback; bounded output and resource ownership;
independent envelope/precision/pixel checks; reproducible tests/coverage/mutation; actual
benchmarks at comparable output; runnable interactive sample and platform limitations.
GPU/compositor/whole-frame timing boundaries must be distinguished. Startup scaling is
not live DPI transition; update completion is not presentation; API reuse is not zero-copy.
Dafny was considered for exact partition bounds, but no installed verifier was found;
no proof or generated verified C# is claimed.
