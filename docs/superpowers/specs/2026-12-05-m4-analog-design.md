# M4 analog waveform design

The user-authorized M4 scope is the original analog milestone. Continue the existing
C#/.NET10, Avalonia/WebGPU/Skia architecture; do not ask for another milestone approval.

## Reuse and choices

Promote the verified experimental exact block hierarchy into a backend-independent Data
library, with independently tested scalar and Vector<double> reduction. Reuse BCL memory
mapping and bounded Channels. ScottPlot SignalConst/SignalXY remain suitable complete
plot controls, but their documented drawing API does not supply this subsystem's exact
caller-owned interval/unknown-count, mapped ownership and incremental snapshot contracts.
Wrapping a complete plot control would replace the approved renderer rather than satisfy
these contracts. A custom shaper/allocator/queue is unnecessary. Current primary sources:
https://scottplot.net/cookbook/5/SignalXY/ and https://scottplot.net/faq/data-gaps/;
https://learn.microsoft.com/dotnet/standard/io/memory-mapped-files.

CPU hierarchy is the default. A separate f32 GPU compute experiment measures full
upload/dispatch/readback and resident dispatch/readback; it does not claim double precision
or a GPU advantage. Retain scalar reference comparisons and unknown counts.

## Data contracts

IAnalogSource is a fixed immutable snapshot: long Count, double TimeOrigin, offsets
relative to that origin, Read(index), CopySamples(start,Span<double>), LowerBound(offset),
StorageBytes and IDisposable. Offsets are finite nondecreasing; duplicates preserve
stable source order. Uniform sources store spacing separately. Nonuniform sources copy
relative offsets. Absolute epoch plus offset is never prematurely cast to float.

AnalogBucket is [Start,EndExclusive), Minimum, Maximum and UnknownCount. NaN is unknown;
infinity is rejected. Empty/all-unknown extrema are NaN. Zero extrema canonicalize to
+0 (documented numeric convention). Bins partition with Int128 products. Index queries
scan exact partial leaves and combine aligned summaries; no raw internal spans escape.
Sources own their copied/mapped storage; indexes borrow sources, which must outlive them.
Disposal/read races must not invalidate active mapped reads. Budgets are explicit.

Streaming uses immutable copied blocks, bounded request admission, acknowledged appends,
atomic publication and fixed maximum sample/block counts. Snapshots preserve old data
after producer disposal. Build only new block reductions; top-level metadata may be
rebuilt boundedly. Cancellation before commit publishes nothing; committed data is never
silently dropped. Rejected inputs do not poison the stream. Do not rebuild old raw data.

## Interactive vertical slice

Extend the rendering adapters through a minimal IViewportFrameSource boundary (dimensions,
revision, typed Execute and TryWritePrimitives), retaining the existing rectangle controller.
WaveformController owns independent horizontal time and vertical voltage scales/history.
At overview, query one exact time interval per screen bin and draw min/max bars; unknown
samples get an explicit marker and no cross-bin polyline connection. At detail, draw raw
adjacent known samples, breaking at unknowns. Clip in doubles before float conversion.
Data preparation is bounded by physical viewport width, not raw dataset length where practical.
The gallery supports mapped100M synthetic samples, spike/unknown fixtures, streaming updates,
pan/zoom/cursors, typed CLI/MCP operations and the existing GPU or Skia host.

## Verification and limits

StrictDoc VF-M4 IDs trace storage, numerical intervals, SIMD, snapshots, streaming,
viewer and compute evidence. Use independent scans, seeded CsCheck, negative/truncated
files, concurrent retirement, zero warmed query allocation, mutation and coverage.
Run100M mapped qualification on available storage, BDN and percentiles. Separate CPU
data preparation, GPU upload/compute/readback, render completion and presentation.
Native AOT is tested with separate RID locks. No physical Linux/macOS,120Hz or input
latency qualification is inferred. Consider Dafny partition bounds/progress if installed;
absence is recorded, never described as a proof.
