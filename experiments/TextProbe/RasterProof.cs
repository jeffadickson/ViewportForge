using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.TextFormatting;
using Avalonia.Platform;
using System.Security.Cryptography;
namespace TextProbe;

/// <summary>Bounded public-API reuse experiment, not a production glyph cache or Unicode conformance suite.</summary>
public static class RasterProof
{
    private const int Width=1024,Height=128,Stride=Width*4;
    private sealed class ExtractedRun(GlyphRun glyphs,Point position) : IDisposable
    {
        internal GlyphRun Glyphs { get; }=glyphs;
        internal Point Position { get; }=position;
        public void Dispose()=>Glyphs.Dispose();
    }
    /// <summary>Shapes installed platform fonts, extracts final visual glyph data, and compares native raster pixels with host drawing.</summary>
    public static void Run()
    {
        Console.WriteLine($"runtime={Environment.Version}; OS={Environment.OSVersion}; Avalonia={typeof(TextLayout).Assembly.GetName().Version}; HarfBuzzSharp={typeof(HarfBuzzSharp.Blob).Assembly.GetName().Version}");
        Console.WriteLine($"raster budget=2 fixed {Width}x{Height} BGRA/RGBA32 native surfaces ({2*Width*Height*4} bytes minimum) +2 fixed managed RGBA buffers ({2*Width*Height*4} bytes); 1024 UTF16/4096 glyph cap; installed fonts are nondeterministic");
        string[] cases=["", "Force = -12.345 kN; sigma = 250 MPa", "e\u0301 A\u030a x\u0308", "السَّلَامُ عَلَيْكُمْ", "x = 12 مرحبا 34 mm", "missing: \U0010ffff", "Fallback: 漢字 हिन्दी"];
        using var host=new RenderTargetBitmap(new PixelSize(Width,Height),new Vector(96,96));
        using var extracted=new RenderTargetBitmap(new PixelSize(Width,Height),new Vector(96,96));
        if((host.Format!=PixelFormat.Bgra8888&&host.Format!=PixelFormat.Rgba8888)||host.Format!=extracted.Format)throw new NotSupportedException("Only matching 32-bit BGRA/RGBA raster formats qualified");
        Console.WriteLine($"native pixel format={host.Format}; alpha={host.AlphaFormat}; fixed DPI=96");
        using(var oversize=new TextLayout(new string('W',1024),Typeface.Default,24,Brushes.White,maxWidth:Width-32,maxHeight:Height-32))
            if(FitsRaster(oversize))throw new InvalidOperationException("Oversize label was admitted");
        Console.WriteLine("oversize raster admission assertion passed (1024 UTF16 valid but too wide)");
        var directPixels=new byte[Stride*Height];var extractedPixels=new byte[Stride*Height];
        int compared=0,totalGlyphs=0,missing=0;
        var defaultFamily=FontManager.Current.DefaultFontFamily.Name;var families=new HashSet<string>();
        Console.WriteLine($"requested default family={defaultFamily}; HarfBuzzSharp NuGet pin=8.3.1.1 (assembly version differs)");
        foreach(var text in cases)
        {
            var input=new TextInput();if(!input.TrySet(text))throw new InvalidOperationException("Fixture input rejected");
            using var layout=new TextLayout(text,Typeface.Default,24,Brushes.White,maxWidth:Width-32,maxHeight:Height-32);
            if(!FitsRaster(layout))throw new InvalidOperationException("Raster budget exceeded");
            var runs=new List<ExtractedRun>();int count=0;double y=16;
            try
            {
                foreach(var line in layout.TextLines)
                {
                    double x=16+line.Start;
                    // TextLine.TextRuns is already in final visual paint order. The ordinary baseline
                    // formula matches pinned TextLineImpl.Draw; custom styles/decorations are excluded.
                    foreach(var run in line.TextRuns)
                    {
                        if(run is not ShapedTextRun shaped)throw new NotSupportedException($"Unexpected run {run.GetType().Name}");
                        var original=shaped.GlyphRun;count=checked(count+original.GlyphInfos.Count);
                        if(count>4096)throw new InvalidOperationException("Glyph budget exceeded");
                        var info=original.GlyphInfos.ToArray();
                        foreach(var glyph in info)
                        {
                            if(!double.IsFinite(glyph.GlyphAdvance)||!double.IsFinite(glyph.GlyphOffset.X)||!double.IsFinite(glyph.GlyphOffset.Y))throw new InvalidOperationException("Invalid host positioning");
                            if(glyph.GlyphCluster<0||glyph.GlyphCluster>text.Length)throw new InvalidOperationException("Invalid host cluster");
                            if(glyph.GlyphIndex==0)missing++;
                        }
                        // Keep exact fallback font object; resolving its family name again would lose identity.
                        var clone=new GlyphRun(original.GlyphTypeface,original.FontRenderingEmSize,original.Characters.ToArray(),info,original.BaselineOrigin,original.BiDiLevel);
                        runs.Add(new(clone,new Point(x,y+line.Baseline-shaped.Baseline)));
                        families.Add(original.GlyphTypeface.FamilyName);
                        Console.WriteLine($"run font={original.GlyphTypeface.FamilyName}; weight={original.GlyphTypeface.Weight}; style={original.GlyphTypeface.Style}; bidi={original.BiDiLevel}; fallbackFamily={original.GlyphTypeface.FamilyName!=defaultFamily}; count={info.Length}; glyphIds=[{string.Join(',',info.Select(g=>g.GlyphIndex))}]; missing={info.Count(g=>g.GlyphIndex==0)}; clusters=[{string.Join(',',info.Select(g=>g.GlyphCluster))}]; advances=[{string.Join(',',info.Select(g=>g.GlyphAdvance.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)))}]; offsets=[{string.Join(';',info.Select(g=>$"{g.GlyphOffset.X:G17},{g.GlyphOffset.Y:G17}"))}]");
                        x+=shaped.Size.Width;
                    }
                    y+=line.Height;
                }
                using(var context=host.CreateDrawingContext())layout.Draw(context,new Point(16,16));
                using(var context=extracted.CreateDrawingContext())
                    foreach(var run in runs)
                        using(context.PushTransform(Matrix.CreateTranslation(run.Position)))context.DrawGlyphRun(Brushes.White,run.Glyphs);
                Copy(host,directPixels);Copy(extracted,extractedPixels);
                if(!directPixels.AsSpan().SequenceEqual(extractedPixels))throw new InvalidOperationException($"Extracted raster differs for {text}");
                int covered=0;
                for(int i=3;i<directPixels.Length;i+=4)if(directPixels[i]!=0)covered++;
                if(text.Length>0&&covered==0)throw new InvalidOperationException("Nonempty fixture has no native coverage");
                if(text.Length==0&&covered!=0)throw new InvalidOperationException("Empty fixture emitted coverage");
                for(int x=0;x<Width;x++)if(directPixels[x*4+3]!=0||directPixels[(Height-1)*Stride+x*4+3]!=0)throw new InvalidOperationException("Vertical raster budget clipped ink");
                for(int row=0;row<Height;row++)if(directPixels[row*Stride+3]!=0||directPixels[row*Stride+(Width-1)*4+3]!=0)throw new InvalidOperationException("Horizontal raster budget clipped ink");
                totalGlyphs+=count;compared++;
                Console.WriteLine($"case utf16={text.Length}; glyphs={count}; runs={runs.Count}; coveragePixels={covered}; exactHostMatch=true; sha256={Convert.ToHexString(SHA256.HashData(directPixels))}");
            }
            finally { foreach(var run in runs)run.Dispose(); }
        }
        Console.WriteLine($"text proof passed: cases={compared}; glyphs={totalGlyphs}; missingGlyphs={missing}; actualFamilies=[{string.Join(',',families)}]; fallbackFonts=reported per visual run; native raster copies are preparation only, not per-frame readback");
        Console.WriteLine("Unsupported/unqualified: color/vertical glyph formats, decorations/custom baseline styles, oversize labels/glyphs, atlas packing/eviction, texture upload, GPU retirement, deterministic font fixtures, total native font memory. Layouts/cloned runs/2 bitmap surfaces disposed.");
    }
    private static bool FitsRaster(TextLayout layout)=>layout.Height<=Height-32&&layout.TextLines.All(line=>line.WidthIncludingTrailingWhitespace<=Width-32);
    private static unsafe void Copy(RenderTargetBitmap bitmap,byte[] destination)
    {
        fixed(byte* pointer=destination)bitmap.CopyPixels(new PixelRect(0,0,Width,Height),(nint)pointer,destination.Length,Stride);
    }
}
