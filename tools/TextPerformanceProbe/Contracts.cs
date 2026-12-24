using System.Runtime.CompilerServices;
using ViewportForge.Avalonia;
namespace TextPerformanceProbe;
/// <summary>Validated native qualification options; output must already exist.</summary>
public sealed record Options(string Output,bool Quick,bool Preview)
{
 /// <summary>Rejects unknown, duplicate and missing arguments before native initialization.</summary>
 public static Options Parse(string[] args){string? output=null;bool quick=false,preview=false;for(int i=0;i<args.Length;i++)switch(args[i]){case "--output" when output is null && i+1<args.Length: output=args[++i];break;case "--quick" when !quick:quick=true;break;case "--preview" when !preview:preview=true;break;default:throw new ArgumentException("Expected --output existing-directory [--quick] [--preview]");}if(output is null||!Directory.Exists(output))throw new ArgumentException("Output directory must exist");return new(Path.GetFullPath(output),quick,preview);}
}
/// <summary>Physical workload contract, with shaped placement count including whitespace.</summary>
public sealed record Case(int Width,int Height,int Size,int Placements){/// <summary>Stable artifact name.</summary>
 public string Id=>$"{Width}x{Height}-{Size}px-{Placements}";}
/// <summary>Bounded pinned-font engineering labels; each UTF16 character is a simple supported glyph.</summary>
public static class Workload
{
 /// <summary>Full requested matrix or one initial native smoke case.</summary>
 public static Case[] Cases(bool quick)=>quick?[new(1280,720,16,256)]:[new(1280,720,16,256),new(1280,720,16,4096),new(3840,2160,16,256),new(3840,2160,16,4096),new(3840,2160,32,256),new(3840,2160,32,4096),new(7680,4320,32,4096)];
 /// <summary>Creates at most32 labels,128 characters each, on integer physical baselines.</summary>
 public static TextLabel[] Labels(Case c,int variant){if(c.Placements is not (256 or 4096)||c.Size is not (16 or 32)||variant is <0 or >31)throw new ArgumentOutOfRangeException(nameof(c));const string alphabet="Force=0123456789kN ΔΩαβγ АБВГД abcdefghijklmnopqrstuvwxyz ";string text=string.Concat(Enumerable.Range(0,128).Select(i=>alphabet[(i+variant)%alphabet.Length]));return Enumerable.Range(0,c.Placements/128).Select(i=>new TextLabel(text,8,i*(c.Size+4)+8)).ToArray();}
}
/// <summary>Untimed differential result; first failing RGBA byte offset, or minus one.</summary>
public sealed record Difference(int MaximumError,int MismatchedPixels,int FirstByte);
/// <summary>Pure measurement calculations and assertion-free allocation boundary.</summary>
public static class Metrics
{
 /// <summary>Nearest-rank percentile over a nonempty finite nonnegative sample.</summary>
 public static double Percentile(double[] samples,double p){if(samples.Length==0||!double.IsFinite(p)||p<=0||p>1||samples.Any(x=>!double.IsFinite(x)||x<0))throw new ArgumentException("Invalid percentile input");var sorted=(double[])samples.Clone();Array.Sort(sorted);return sorted[(int)Math.Ceiling(p*sorted.Length)-1];}
 /// <summary>Counts pixels exceeding per-channel absolute tolerance, retaining actual maximum.</summary>
 public static Difference Compare(byte[] a,byte[] b,int tolerance){if(a.Length!=b.Length||a.Length%4!=0||tolerance is <0 or >255)throw new ArgumentException("Invalid image");int max=0,count=0,first=-1;for(int i=0;i<a.Length;i+=4){bool bad=false;for(int j=0;j<4;j++){int d=Math.Abs(a[i+j]-b[i+j]);max=Math.Max(max,d);if(d>tolerance){bad=true;if(first<0)first=i+j;}}if(bad)count++;}return new(max,count,first);}
 /// <summary>Measures only the action on the current thread; no assertions or formatting in region.</summary>
 [MethodImpl(MethodImplOptions.NoInlining)] public static long Allocated(Action action){long before=GC.GetAllocatedBytesForCurrentThread();action();return GC.GetAllocatedBytesForCurrentThread()-before;}
}
