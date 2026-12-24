# Text qualification reuse assessment — 2026-12-07

The outcome is a local comparison of ViewportForge's existing text paths. This is
not a new font engine, renderer selection or package migration. Reuse Avalonia's
existing shaping, pinned Noto Sans, retained Skia frames, the completion-safe
WebGPU glyph atlas and existing BenchmarkDotNet/test tooling.

The primary comparison feeds the same masks, integer placements, white source-over
and opaque target to WebGPU and the current Skia image adapter on CPU/GPU. This
qualifies supported adapter costs but does not establish Skia's best native text
performance: the adapter issues a cached-image draw for each glyph. Therefore a
secondary Skia positioned-text-blob reference uses the same shaped glyph IDs and
rounded baselines, one shared typeface per case, and Skia's native text cache.
It independently rasterizes coverage; report actual pixel deviations separately.
The tool owns immutable blobs and releases them after compositor use; it does not
change production ownership or public APIs.

Exact repository versions remain Avalonia11.3.23 and SkiaSharp2.88.9, with the
existing Dawn runtime/binding lock profile. These results describe those versions,
not every Skia version/API. No dependency, downloaded font or redistributed asset
was added. Existing OFL font bytes/provenance/notice remain authoritative.

Primary API evidence checked at the pinned tags:

- [Avalonia Skia lease](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Skia/Avalonia.Skia/ISkiaSharpApiLeaseFeature.cs)
  exposes a nullable borrowed GRContext and optional platform lease. A null context
  is unavailable GPU rendering; a failed GPU surface creation is an explicit error.
- [Avalonia GL context](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Avalonia.OpenGL/IGlContext.cs)
  and [GL metadata](https://github.com/AvaloniaUI/Avalonia/blob/11.3.23/src/Avalonia.OpenGL/GlInterface.cs)
  provide renderer/vendor/version identity. The actual native run identifies
  ANGLE/D3D11 on Intel UHD630; WebGPU identifies D3D12 on that machine.
- [SkiaSharp GRContext](https://github.com/mono/SkiaSharp/blob/v2.88.9/binding/Binding/GRContext.cs)
  confirms synchronous flush/submit. The benchmark waits for completion, rather
  than mistaking API return after encoding for completed GPU work.
- Existing ADR0009/0010 document font/cache reuse and public glyph batching.

Rejected comparison shortcuts: synthetic masks alone do not measure actual shaping;
CPU Skia alone omits the available GPU path; only the per-image Skia adapter would
overstate a general comparison with Skia; native FPS alone conflates pacing and
presentation. The chosen controlled comparison plus native reference exposes these
differences without replacing the production subsystem.

Future adoption of native blobs in the production Skia adapter requires preserving
the current retained-reader/disposal, glyph coverage, clipping, DPI and ordering
contracts. Passing benchmark images does not silently authorize that migration.
Small numerical routines use analytical/property tests; no Dafny proof is claimed
for native rendering or performance measurements.
