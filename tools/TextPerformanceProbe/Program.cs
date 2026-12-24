using Avalonia.Platform;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using TextPerformanceProbe;
using ViewportForge.Avalonia;

try{ProbeApp.Options=Options.Parse(args);return AppBuilder.Configure<ProbeApp>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);}catch(Exception e){Console.Error.WriteLine(e);return 1;}
/// <summary>Visible native host; glyph preparation stays on its UI owner.</summary>
public sealed class ProbeApp:Application
{
 /// <summary>Validated process options.</summary>
 public static Options Options {get;set;}=null!;
 /// <inheritdoc/>
 public override void OnFrameworkInitializationCompleted(){if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d){var view=new ProbeControl();d.MainWindow=new Window{Title="ViewportForge physical text qualification",Width=1100,Height=700,Content=view};d.MainWindow.Opened+=(_,_)=>Dispatcher.UIThread.Post(()=>{try{view.Prepare();}catch(Exception e){Console.Error.WriteLine(e);d.Shutdown(1);}});}base.OnFrameworkInitializationCompleted();}
}
internal sealed class Prepared:IDisposable
{
 internal required NativeTextFrame[] NativeFrames;internal required double[] NativePreparationMs;internal required long[] NativePreparationBytes;internal required Case Case;internal required SkiaTextFrame[] Frames;internal required double[] PreparationMs;internal required long[] PreparationBytes;internal required int Masks;internal required long Payload;
 public void Dispose(){foreach(var f in Frames)f.Dispose();foreach(var f in NativeFrames)f.Dispose();}
}
internal sealed class ProbeControl:Control
{
 private Prepared[]? prepared;private int started;private SkiaSharp.SKImage? preview;
 // Publication, drawing and retirement share a short gate; the benchmark never holds it.
 private readonly object previewGate=new();private bool detached;
 protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e){lock(previewGate){detached=true;preview?.Dispose();preview=null;}base.OnDetachedFromVisualTree(e);}
 internal void Prepare()
 {
  var all=new List<Prepared>();var pending=new List<SkiaTextFrame>();var pendingNative=new List<NativeTextFrame>();
  try
  {
   var cases=Workload.Cases(ProbeApp.Options.Quick).Concat(new[]{new Case(320,120,16,256),new Case(320,120,32,256)});
   foreach(var c in cases)
   {
    using var provider=new AvaloniaGlyphCache();var frames=new SkiaTextFrame[32];var times=new double[32];var bytes=new long[32];var nativeFrames=new NativeTextFrame[32];var nativeTimes=new double[32];var nativeBytes=new long[32];
    long fontLoadBytesStart=GC.GetAllocatedBytesForCurrentThread(),fontLoadStart=System.Diagnostics.Stopwatch.GetTimestamp();using var nativeTypeface=NativeTextFrame.LoadTypeface();double fontLoadMs=System.Diagnostics.Stopwatch.GetElapsedTime(fontLoadStart).TotalMilliseconds;long fontLoadBytes=GC.GetAllocatedBytesForCurrentThread()-fontLoadBytesStart;
    for(int v=0;v<32;v++)
    {
     var labels=c.Width==320?new[]{new TextLabel("Force ΔΩ АБ -12.34 kN       ", -8,-4),new TextLabel("Force ΔΩ АБ -12.34 kN",8,4),new TextLabel("edge clip",300,100)}:Workload.Labels(c,v);
     long before=GC.GetAllocatedBytesForCurrentThread(),start=System.Diagnostics.Stopwatch.GetTimestamp();
     var status=provider.TryPrepareLabels(labels,c.Size,out var f);times[v]=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;bytes[v]=GC.GetAllocatedBytesForCurrentThread()-before;
     if(status!=ViewportForge.Text.TextStatus.Success||f is null)throw new InvalidOperationException($"Pinned font preparation {status}");
     pending.Add(f);if(c.Width!=320&&f.GlyphCount!=c.Placements)throw new InvalidOperationException("Unexpected shaping count");frames[v]=f;before=GC.GetAllocatedBytesForCurrentThread();start=System.Diagnostics.Stopwatch.GetTimestamp();var native=NativeTextFrame.Prepare(labels,c.Size,nativeTypeface);nativeTimes[v]=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;nativeBytes[v]=GC.GetAllocatedBytesForCurrentThread()-before;if(v==0){nativeTimes[v]+=fontLoadMs;nativeBytes[v]+=fontLoadBytes;}pendingNative.Add(native);if(native.GlyphCount!=f.GlyphCount)throw new InvalidOperationException("Native shaping count mismatch");nativeFrames[v]=native;
    }
    all.Add(new(){NativeFrames=nativeFrames,NativePreparationMs=nativeTimes,NativePreparationBytes=nativeBytes,Case=c with { Placements=frames[0].GlyphCount },Frames=frames,PreparationMs=times,PreparationBytes=bytes,Masks=provider.Count,Payload=provider.StorageBytes+provider.NativeImageBytes});pending.Clear();pendingNative.Clear();
   }
   prepared=all.ToArray();InvalidateVisual();
  }
  catch{foreach(var f in pendingNative)f.Dispose();foreach(var f in pending)f.Dispose();foreach(var p in all)p.Dispose();throw;}
 }
 public override void Render(DrawingContext context){base.Render(context);if(prepared is not null)context.Custom(new Operation(this,new Rect(Bounds.Size)));}
 private sealed class Operation(ProbeControl owner,Rect bounds):ICustomDrawOperation
 {
  public Rect Bounds=>bounds;public bool HitTest(Point p)=>false;public bool Equals(ICustomDrawOperation? other)=>false;public void Dispose(){}
  public void Render(ImmediateDrawingContext context){var feature=context.TryGetFeature<ISkiaSharpApiLeaseFeature>();if(feature is null)return;using var lease=feature.Lease();if(Interlocked.Exchange(ref owner.started,1)==0){int code=0;try{using(var platform=lease.TryLeasePlatformGraphicsApi()){if(platform?.Context is Avalonia.OpenGL.IGlContext gl)File.WriteAllText(Path.Combine(ProbeApp.Options.Output,"skia-renderer.txt"),$"{gl.GlInterface.Renderer}\n{gl.GlInterface.Vendor}\n{gl.GlInterface.Version}\n");}var produced=Runner.Run(owner.prepared!,lease.GrContext,ProbeApp.Options);lock(owner.previewGate){if(owner.detached)produced.Dispose();else{owner.preview?.Dispose();owner.preview=produced;}}}catch(Exception e){Console.Error.WriteLine(e);code=1;}finally{foreach(var p in owner.prepared!)p.Dispose();}int result=code;Dispatcher.UIThread.Post(()=>{if(!ProbeApp.Options.Preview||result!=0)((IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).Shutdown(result);else owner.InvalidateVisual();});}lock(owner.previewGate){if(!owner.detached&&owner.preview is {} image){lease.SkCanvas.Save();lease.SkCanvas.ClipRect(new(0,0,(float)bounds.Width,(float)bounds.Height));lease.SkCanvas.DrawImage(image,new SkiaSharp.SKRect(0,0,(float)bounds.Width,(float)bounds.Height));lease.SkCanvas.Restore();}}}
 }
}








