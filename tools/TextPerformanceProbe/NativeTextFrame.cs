using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using SkiaSharp;
using ViewportForge.Avalonia;
namespace TextPerformanceProbe;

/// <summary>Secondary native Skia positioned-text reference. Immutable after UI-thread shaping.</summary>
/// <remarks>Shares glyph identifiers and rounded baseline positions with the mask path, but Skia rasterizes its own coverage.</remarks>
internal sealed class NativeTextFrame:IDisposable
{
 private readonly SKTextBlob blob;
 internal int GlyphCount {get;}
 private NativeTextFrame(SKTextBlob blob,int count){this.blob=blob;GlyphCount=count;}
 /// <summary>Loads one pinned native face for all variants in a case; blobs retain native font references.</summary>
 internal static SKTypeface LoadTypeface()
 {
  using var stream=AssetLoader.Open(new Uri("avares://ViewportForge.Avalonia/Assets/Fonts/NotoSans-Regular.ttf"));
  return SKTypeface.FromStream(stream)??throw new InvalidOperationException("Pinned Skia face unavailable");
 }
 internal static NativeTextFrame Prepare(ReadOnlySpan<TextLabel> labels,int pixelSize,SKTypeface nativeTypeface)
 {
  using var nativeFont=new SKFont(nativeTypeface,pixelSize){Edging=SKFontEdging.Antialias,Subpixel=false};
  try
  {
   var face=new Typeface(new FontFamily(AvaloniaGlyphCache.FontFamilyUri));
   if(!FontManager.Current.TryGetGlyphTypeface(face,out var glyphTypeface))throw new InvalidOperationException("Pinned shaping face unavailable");
   using var builder=new SKTextBlobBuilder();int count=0;
   foreach(var label in labels)
   {
    using var layout=new TextLayout(label.Text!,face,pixelSize,Brushes.White);double y=label.Y;
    foreach(var line in layout.TextLines)
    {
     double x=label.X+line.Start;
     foreach(var run in line.TextRuns)
     {
      if(run is not ShapedTextRun shaped||!ReferenceEquals(shaped.GlyphRun.GlyphTypeface,glyphTypeface))throw new InvalidOperationException("Unexpected fallback or unshaped native text");
      var original=shaped.GlyphRun;var glyphs=new ushort[original.GlyphInfos.Count];var positions=new SKPoint[glyphs.Length];double advance=0;int index=0;
      foreach(var glyph in original.GlyphInfos)
      {
       if(glyph.GlyphIndex==0)throw new InvalidOperationException("Missing pinned glyph");
       glyphs[index]=glyph.GlyphIndex;
       positions[index]=new((float)Math.Round(x+original.BaselineOrigin.X+advance+glyph.GlyphOffset.X,MidpointRounding.AwayFromZero),(float)Math.Round(y+line.Baseline-shaped.Baseline+original.BaselineOrigin.Y+glyph.GlyphOffset.Y,MidpointRounding.AwayFromZero));
       advance+=glyph.GlyphAdvance;index++;count++;
      }
      var buffer=builder.AllocatePositionedRun(nativeFont,glyphs.Length);buffer.SetGlyphs(glyphs);buffer.SetPositions(positions);x+=shaped.Size.Width;
     }
     y+=line.Height;
    }
   }
   return new(builder.Build()??throw new InvalidOperationException("Native blob creation"),count);
  }
  catch{throw;}
 }
 internal void Draw(SKCanvas canvas,SKPaint paint,float x,float y)=>canvas.DrawText(blob,x,y,paint);
 public void Dispose()=>blob.Dispose();
}


