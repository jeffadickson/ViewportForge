# M3 bounded monochrome glyph cache and viewport text

Continue the authorized M3 roadmap after ba6c7ff. Reuse the proven Avalonia 11.3.23
TextLayout/GlyphRun path, existing SkiaSharp 2.88.9 and a pinned unmodified Noto Sans
regular font with its exact OFL notice. No shaper or font runtime is added. This
slice implements CPU mask ownership and a working native viewport consumer; WebGPU
atlas upload/pipeline and complete M3 acceptance remain explicit subsequent gates.

## Reuse and design ruling

The prior text proof established public extraction/raster fidelity. A new shaper,
custom rectangle packer and cache eviction are unnecessary here. Use fixed 64x64
cells, one-pixel transparent padding and append-only admission. This removes cell
reuse races entirely: a prepared frame never sees a different glyph at its index.
Capacity returns a typed failure, not eviction or growth. A future GPU cache must
add completion-aware ownership before permitting eviction; these CPU tests do not
qualify GPU lifetime. Considered Dafny candidate: bounds of slot*4096+row*64+column.
Use checked bounded arithmetic plus properties in this slice, without a proof claim.

## Host-independent contract (ViewportForge.Text)

No Avalonia/Skia dependency. Define TextStatus { Success, InvalidInput,
CapacityExceeded, MissingGlyph, Unsupported }. GlyphKey(ulong FaceId, ushort GlyphIndex,
int PixelSize) identifies the exact provider face and integer physical size (1..64).
FaceId and GlyphIndex must be nonzero. No subpixel phase: positions snap to integer
physical pixels; do not claim fractional host raster equality.

GlyphEntry(ulong AtlasId,int Index,int Width,int Height,int BearingX,int BearingY)
identifies immutable compact mask dimensions and baseline bearings. GlyphAtlas(int
capacity=256) preallocates capacity*4096 bytes, metadata and a bounded Dictionary.
Capacity is 1..256. Read-only Capacity, Count and StorageBytes account payload.
TryGet(GlyphKey,out GlyphEntry) returns bool. TryAdd(GlyphKey,int width,int height,
int bearingX,int bearingY,ReadOnlySpan<byte> alpha,out GlyphEntry) returns TextStatus.
Dimensions are 0..62, both zero or both nonzero; bearings are -64..64; compact alpha
length equals width*height. Validate before publication. A duplicate valid key returns
the existing immutable entry without overwriting. Capacity/malformed failure leaves
count, bytes and existing entries unchanged. TryCopyMask(GlyphEntry,Span<byte>) returns
false and leaves destination untouched for foreign/forged entry or insufficient size.
Use a per-atlas incarnation ID and exact stored metadata comparison. Existing tiles
are immutable; synchronize access. Dispose is idempotent and rejects subsequent
methods; buffers are managed and not returned to a pool behind borrowers. No span
into internal storage escapes. No reset or eviction is exposed.

## Avalonia and Skia adapter

Add AvaloniaGlyphCache to ViewportForge.Avalonia, backed by GlyphAtlas and the pinned
embedded Noto Sans face. TryPrepare(string? text,int pixelSize,out SkiaTextFrame? frame)
returns TextStatus; UTF16 limit1024, glyph limit4096, integer physical size1..64.
Reject malformed UTF16, missing glyphs and host fallback to a different face rather
than silently relying on installed fonts. Shape on the UI/creating thread using
TextLayout. For each glyph use actual host placement, offsets and baseline, snapped
explicitly to integer pixels. Rasterize a standalone glyph through public GlyphRun
and RenderTargetBitmap APIs. Ink bounds plus padding must fit; oversized returns
Unsupported, never cropped. Cache hits never rasterize again. Store alpha masks;
construct bounded immutable white-premultiplied Skia images for the native consumer.
Report Count, RasterizedGlyphs, StorageBytes (CPU masks, with native image payload
separately documented). Empty text succeeds with an empty frame.

Frame publication is atomic, but a failed label may leave valid newly cached glyphs
resident: that warm-cache side effect is intentional, bounded and documented. No
partial text frame escapes. SkiaTextFrame is IDisposable with Retain() returning an
independently disposable wrapper over shared immutable glyph positions/resources.
Draw(SKCanvas,SKPaint,float originX=0,float originY=0) uses physical pixels and caller
paint, white monochrome glyphs. Disposing provider prevents future preparation but
retained frames remain drawable; native images retire only after the final frame.
Do not let UI replacement dispose a compositor borrower. Layouts and raster scratch
are owner-thread resources; retained images are immutable consumer resources.

EngineeringViewport.SetTextFrame(SkiaTextFrame?) retains a private lease; Render's
custom operation retains its own lease, draws after geometry with the same physical
transform/local clip, and releases on operation disposal. Control.Dispose releases
its text lease. This is a rendering API, not a new user editing command. Sample
constructs a provider and label once, publishes it, then disposes caller ownership;
window close disposes provider/control safely. Labels remain fixed physical size;
live DPI style reflow is not qualified here. Add repeated warm-frame checks and
actual native rendering smoke. Never perform framebuffer readback in normal frames.

## Verification and evidence

TDD: independent synthetic alpha fixtures, clipping/padding, duplicates, forged and
foreign entries, saturation, all bounds, disposal, warmed zero allocations in pure
cache lookup/copy. CsCheck seeded dimensions/mask roundtrips and malformed keys.
Native isolated TextTests: font SHA/provenance, representative engineering symbols,
combining marks, empty/malformed/missing inputs, mask vs host integer-glyph raster,
warm raster counter, saturation, retained frames after owner disposal, and local
canvas clip. Compare direct host per-glyph integer placement, not a false promise
of exact fractional whole-label host rendering. Keep native desktop opt-in distinct
from physical GPU qualification. Collect Coverlet line/branch and relevant Stryker.
Run Windows/Linux and separate-RID AOT smoke, capture the rendered native gallery.
Record exact source/artifact hashes, seeds, budgets, native-cache limitations and
remaining GPU gates. No push or CI dispatch is authorized.
