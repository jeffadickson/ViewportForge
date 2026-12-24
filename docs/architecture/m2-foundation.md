# M2 rendering foundation conventions

The reusable libraries live under src and do not reference experiments. Core uses only
BCL types; Rendering references Core. WebGPU/Reference/Skia implement the same coarse
frame contract. The camera, command generation, resource owner, backend and host remain
separate. Native/composed Avalonia hosts from M1 are experiments, not dependencies.

## Coordinates and colors

Camera2D stores a double world origin and positive double physical-pixels/world-unit
scale. Project subtracts the origin before multiplying. Unproject, Pan and ZoomAt retain
the representability limits of binary64 input. TimestampDifference subtracts Int64
values in Int128 before converting the difference to double; it cannot recover sub-ULP
detail after that conversion. Positive pixel Y points down; pan deltas move content.
DPI conversion belongs to the application adapter before creating primitive records.

Numerical tests use a documented pixel error budget: four world ULPs at the origin or
anchor, scaled into pixels, plus 32 binary64 rounding units relative to pixel magnitude.
This is a tested finite bound, not a proof for arbitrary input sequences. Nonfinite,
underflowed zero scales and overflowed transforms fail instead of publishing invalid state.

Primitive is a sequential unmanaged 64-byte record: Geometry, Clip, Color, Parameters,
each a Vector4. It holds already-rebased physical-pixel values, never absolute engineering
coordinates. Components/widths/extents are bounded to magnitude 8192. The former 1e6
range passed finite-arithmetic checks but failed a near-limit native AA comparison.
Adapters must cull/clip longer geometry in double precision before float conversion.
The limit does not constrain the double world origin or dataset extent.

Rectangles use (x,y,width,height); circles use square bounds; lines use two endpoints
and physical stroke width. Kind is Parameters.X (0 rectangle, 1 circle, 2 segment).
Zero-area rectangles/circles and zero-width lines are empty. Coincident segment endpoints
form a disk. All fields validate before changing pixels or uploading a batch. PrimitiveBatch
has fixed caller-selected capacity and rejects full/invalid additions without mutation.

Clip is half-open at pixel centers (x+.5,y+.5). Upper bounds are formed with FLOAT32
x+width/y+height, matching the wire format, then compared. Skia converts this center rule
to integer clipping bounds instead of relying on native fractional clip tie-breaking.
Geometry is expanded to triangles and intersected with clip/viewport bounds before
rasterization; fragment clipping still enforces the exact half-open rule.

Colors are straight RGBA numeric UNORM channels, not a color-managed linear-light promise.
Coverage is clamp(.5 - signedDistance,0,1). Output is premultiplied source-over into an
RGBA8 attachment, quantized after each primitive. Reference implements these rules in
CPU code with independent analytical tests. GPU fixtures allow at most 2/255 channel
error; tested near-limit lines/circles preserve this threshold. This finite fixture set
does not establish a universal shader error bound. Skia uses its native rasterizer;
opaque interiors agree, AA edge coverage differs (documented fixture tolerance 96/255,
with up to a full channel possible in general). It is a performance baseline/fallback,
not the pixel-conformance oracle. Missing engineering samples must be split by a data
adapter; rejecting a malformed batch is not an unknown-data-to-zero policy.

## Ownership, backpressure and recovery

IRenderBackend operations belong to the constructing render thread. Immutable WebGPU
adapter diagnostic metadata is readable without thread dispatch; dimensions/statistics
and rendering operations enforce the owner. Submission consumes a stable caller span
only during the call. After Success returns, the caller may reuse its batch storage.

WebGPU owns its context, device, callbacks, target and one persistent three-region vertex
buffer. Full regions return Busy. Poll processes ready callbacks with zero-time WaitAny;
WaitIdle accepts finite budgets from zero through one minute (infinity is invalid on all
backends). This is a GPU wait budget, not a hard realtime guarantee about native driver
or callback execution. A typical render worker waits for completion/notification and
retries the latest authoritative camera frame; it must not queue unbounded obsolete views.
The gallery deliberately serializes completion for comparable measurements. The GPU
tests separately fill all three regions and assert Busy without an implicit poll.

FrameTicket identity denotes the backend/device incarnation, retained across target
resize. FrameScheduler reservations submit in serial order; canceled gaps are legal.
Completion watermarks retire older submitted frames. Foreign, canceled, completed or
lost-generation tickets cannot alias a live slot. Loss invalidates tickets; creation
references remain owned until Dispose. The caller recreates a backend and resubmits its
retained engineering geometry. Automatic host/device resurrection is not implemented.

Resize returns Busy for active frames. Replacement resources are staged and committed
only after success; unchanged size is a fast path. Recoverable pre-submit encoding
failures roll back reservations. Failure after untracked submission or readback failure
is terminal. LastFailure preserves bounded managed-boundary diagnostics; native errors
are logged without throwing across the ABI. Explicit ReadPixels is a qualification/export
operation, allocates native readback resources and waits; normal frames never read back.

ResourceBytes counts owned buffer/target or CPU pixel payload, not total managed/native
or driver memory. UploadedBytes counts actual queue writes, including writes whose later
encoding fails. DrawCalls counts submitted GPU draws, or native/software primitive
dispatches on CPU backends; these are intentionally different baseline metrics.
Steady managed allocation checks do not measure native encoder/pass/driver allocation.

The pinned native API requires internal resource references to keep submitted work safe;
last instance release cancels pending futures. NativeCompletion retains separate owner
and callback references, including abandoned result handles. ErrorState relies on the
device-loss/cancellation callback lifecycle. All driver creation-failure schedules and
native-heap reclamation remain unproved; tests exercise actual device destruction and
injected failures with real pending map callbacks, not a universal loss proof.
After terminal loss or disposal, InFlight describes cleared application tracking, not a
claim that all driver work completed successfully; lost work is not counted as Completed.

## Consumer and milestone boundary

PrimitiveGallery executes a shared typed command, reports explicit timing boundaries and
can export diagnostic PNG/PPM without overwriting an existing file. Its core render handler
also serves tests and benchmarks. Full UI/CLI/MCP command discovery, undo/redo, selection,
text/atlas, grids and interactive hosting belong to M3. World-space visibility indexing,
large analog/digital datasets and CAD geometry remain later work. M2 is the foundation,
not final packaging, complete hardware qualification or presentation-latency acceptance.
