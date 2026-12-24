# Local GPU text qualification — 2026-12-07

**Verdict: local completed-rendering qualification finished.** WebGPU is useful on
this Intel UHD630, especially at4K/8K. It is not universally faster than CPU Skia
for small text workloads. This qualifies the tested rendering paths and measured
workloads, not monitor120Hz, input latency, all platforms or allocation-free updates.

## Machine and comparison

Windows build26300.10075; Intel Core i5-10505,6cores/12logical; Intel UHD630,
driver31.0.101.2141. .NET SDK10.0.404/runtime10.0.15, Avalonia11.3.23,
SkiaSharp2.88.9, BenchmarkDotNet0.15.8. Actual Skia GPU renderer:
ANGLE2.1.25606/OpenGL ES3 over Intel D3D11; WebGPU: physical integrated D3D12.
These are offscreen physical-GPU targets, including8K; no8K monitor is implied.
The normal desktop remained active; clocks/background load were not laboratory-controlled.

Five paths use the pinned Noto Sans face and identical shaped integer baselines:

- WebGPU instanced glyph atlas.
- Current `SkiaTextFrame.Draw` image adapter on CPU and GPU, using identical masks.
- Secondary native Skia positioned text blobs on CPU and GPU, using one shared
  typeface per case and Skia's own glyph cache/rasterization.

The native Skia reference avoids treating an inefficient adapter as the capability
of Skia itself. It is a qualification prototype, not a production adapter replacement.
There were50cached masks per main case;4096shaped placements include3840visible
glyph masks in the static case. Whitespace/visibility traversal differs by adapter.

## Completed frame results

Pooled three-round static-frame medians, milliseconds. Every frame clears the full
target, draws text and completes. GPU numbers include host work and a synchronous
completion wait. They are not GPU timestamps or presentation measurements.

| Physical target / font / shaped placements | WebGPU | Native Skia GPU | Native Skia CPU |
|---|---:|---:|---:|
|1280x720 /16px /256|0.395|0.893|0.149|
|1280x720 /16px /4096|1.29|1.32|1.13|
|3840x2160 /16px /256|0.39|4.30|2.79|
|3840x2160 /16px /4096|1.28|4.84|4.05|
|3840x2160 /32px /256|0.47|4.38|2.70|
|3840x2160 /32px /4096|2.27|5.33|5.92|
|7680x4320 /32px /4096|1.49|8.87|15.29|

At4K/16px/4096placements, the WebGPU median completed frame was about3.8times
faster than the native Skia GPU reference. This includes clear/API/completion costs;
it is not a claim that the glyph kernel itself is3.8times faster. Clear-only controls
are in the detailed results. Do not subtract percentiles to infer isolated glyph cost
or infer monotonic resolution scaling from these finite measurements.

WebGPU's pooled p99 was below1000/120ms in all21main text cases (seven workloads,
static/moving/cached-changing). A strict every-frame objective was missed: the4K/
32px/4096 cached-changing case had p99=4.5016ms and worst=13.9147ms. Other main
WebGPU text cases stayed within the budget in the observed samples. Native Skia GPU
also met the p99 objective for the tested4K cases, but not the8K dense cases.

The current Skia GPU **image adapter** was much slower for dense text: for example,
the720p/4096 pooled static median was400.1509ms. Native Skia text batching was
around1.3ms there. This is an important production-adapter performance gap, not a
general claim that Skia is hundreds of times slower than WebGPU. CPU image drawing
is also included in the full results.

See [all180pooled series](text-qualification-details.md) and the
[machine-readable summary](text-qualification-summary.json) for p50/p95/p99/worst,
actual counts, allocations, visible counts and per-workload budget outcomes.

## Method and evidence

Nine cases (seven main plus clipped/overlapping16/32px fixtures), four scenarios
(static, moving,32retained changed-label variants, clear-only), five backends and
three rounds produced **540round series /109757measured frames**. Backend order
reverses on the alternate round. Samples are bounded12..240 after1000ms summed
measured drawing; warmup10..60 after250ms. All actual counts are retained. Low-count
p99 can equal the observed maximum and does not establish a population-tail bound.
Some short changing series do not visit all32variants.

The independent NativeAOT `TextPerformanceSummary` parser validated every CSV series
against its JSON count, percentiles, maximum, allocation sum, final visibility and
budget flag. It rejects missing/undersampled series and mismatched timing data.
Analytical self-tests and actual corrupted-time/undersampled-JSON controls passed.
Percentiles pool raw samples across rounds; they are not averages of percentiles.

All144untimed image comparisons passed the2-level/channel tolerance; maximum error
was1 and no pixel exceeded tolerance. This includes the independent-coverage native
Skia references. Original identical-mask comparisons abort on failure. PNG encoding,
CSV formatting, readback and filesystem writes are outside measured regions.

All109757measured frames reported0current-thread managed bytes, with an escaping
1048-byte positive control. This is a retained-frame hot-path result, not whole-app
or native-allocation qualification. BenchmarkDotNet independently measured4K/16px/
4096image-adapter CPU Skia at5.432ms mean and completed WebGPU at1.348ms mean
(ShortRun,3iterations; wide error intervals). Its MemoryDiagnoser reported26B/op
and7B/op respectively. Those process-total allocation measurements have a different
scope; the allocation sources were not attributed here. They must not be relabelled
zero. See [BDN output](text-qualification-bdn.md) and the
[pinned BDN counter implementation](https://github.com/dotnet/BenchmarkDotNet/blob/v0.15.8/src/BenchmarkDotNet/Engines/GcStats.cs).

## Preparation, uploads and memory

Preparing new immutable text frames still allocates and shapes on the owner thread:

| Workload | First provider/cache preparation ms | Warm preparation median ms | Warm median managed bytes |
|---|---:|---:|---:|
|256placements /16px, first process case|132.2702|0.8457|66200|
|4096placements /16px,4K case|15.7930|3.2027|1057736|
|4096placements /32px,4K case|9.9588|2.1930|1057736|

The first case includes process/global font/JIT warming; later per-provider cold
samples are not independent process-cold trials. Native blob preparation is measured
separately and includes its shared font load in sample0. Cached-changing rendering
excludes all this preparation. Therefore allocation-free dynamic text updates and
end-to-end update latency remain open.

For4K/16px/4096static, WebGPU measured58982400upload bytes and240glyph draw calls
over240frames:245760bytes/frame, one instanced draw/frame. Warm cell masks were
resident. Requested GPU payload was35799040bytes at4K, up to135331840bytes at8K.
These payload counters exclude opaque driver overhead. Skia's internal GPU draws/
uploads are unmeasured; its shared GRContext cache counters also include Avalonia
and earlier resources. Preparation-cache payload counts are publication-time source
payload, not a complete retained snapshot/native memory census.

End-of-profile process private bytes1894281216 and working set1950334976 include
readbacks, exported images, retained frames, native caches and runtime overhead;
they are not steady rendering memory or GPU allocation totals. WebGPU owned-device
initialization and borrowed Skia surface creation are recorded separately and cannot
be compared as equivalent complete application startup. For the representative4K/
16px/4096case, owned WebGPU initialization was101.4638ms and its first draw21.9895ms.

## Qualification boundary and follow-ups

- Replace the current Skia per-image GPU text adapter with a retained native-blob
  path only after preserving clipping, reader lifetimes, font coverage and ordering.
  The reference demonstrates an opportunity; production behavior was not migrated.
- Avoid unnecessary reshaping/publication for unchanged labels; measure actual
  pan/streaming text updates before claiming allocation-free application rendering.
- Display/input latency, frame pacing, mixed primitive scenes, broad font coverage,
  live mixed-DPI, endurance, opaque native allocations, device loss and other hardware/
  operating systems remain separate qualification. No broad M7 closure is implied.

Verification, source/binary provenance, the preview lifetime correction and exact
commands are in [verification record](../verification/text-performance-results.md).
