using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ViewportForge.Automation;
using ViewportForge.Avalonia;
using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Rendering;
using ViewportForge.Text;
using ViewportForge.Waveforms;

try { TimingApplication.Options=TimingOptions.Parse(args); }
catch(Exception e) when(e is ArgumentException or IOException or PlatformNotSupportedException)
{Console.Error.WriteLine(e.Message);return 2;}
int exit=AppBuilder.Configure<TimingApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
return TimingApplication.Failed!=0?1:exit;

internal sealed record TimingOptions(bool Gpu,bool Smoke,bool Mcp,int Width,int Count,string? Mapped)
{
 internal static TimingOptions Parse(string[] args)
 {
  bool gpu=false,smoke=false,mcp=false;int width=8,count=100000;string? mapped=null;
  for(int i=0;i<args.Length;i++)switch(args[i])
  {
   case "--gpu":gpu=true;break;case "--smoke":smoke=true;break;case "--mcp":mcp=true;break;
   case "--width" when ++i<args.Length:if(!int.TryParse(args[i],out width)||width is <1 or >64)throw new ArgumentException("--width requires1..64");break;
   case "--events" when ++i<args.Length:if(!int.TryParse(args[i],out count)||count is <128 or >1000000)throw new ArgumentException("--events requires128..1000000");break;
   case "--mapped" when ++i<args.Length:mapped=Path.GetFullPath(args[i]);if(!File.Exists(mapped))throw new FileNotFoundException("Mapped file missing",mapped);break;
   default:throw new ArgumentException("Use --gpu --smoke --mcp --width1..64 --events128..1000000 --mapped FILE (space-separated values)");
  }
  if(smoke&&mcp)throw new ArgumentException("Choose --smoke or --mcp");if(gpu&&!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Native GPU child surface requires Windows; use Skia elsewhere");
  return new(gpu,smoke,mcp,width,count,mapped);
 }
}
internal sealed class TimingApplication:Application
{
 internal static TimingOptions Options=null!;internal static int Failed;
 public override void Initialize(){Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Dark;}
 public override void OnFrameworkInitializationCompleted(){if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d){d.ShutdownMode=ShutdownMode.OnExplicitShutdown;d.MainWindow=new TimingSession(Options,d).Window;}base.OnFrameworkInitializationCompleted();}
}

// Workers prepare immutable data; all controller/host operations stay on the UI dispatcher.
internal sealed class TimingSession
{
 private readonly TimingOptions options;private readonly CancellationTokenSource stop=new();
 private readonly TextBlock status=new(){Margin=new(8),TextWrapping=TextWrapping.NoWrap};
 private IDigitalSource? owned;private DigitalWaveformController? controller;
 private EngineeringViewport? skia;private WebGpuViewportHost? gpu;private AvaloniaGlyphCache? glyphs;
 private readonly TaskCompletionSource ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
 private Task loading=Task.CompletedTask,automation=Task.CompletedTask,smoke=Task.CompletedTask;
 private bool closed;private ulong labelsRevision=ulong.MaxValue;
 internal Window Window{get;}
 internal TimingSession(TimingOptions options,IClassicDesktopStyleApplicationLifetime desktop)
 {
  this.options=options;Window=new(){Title="ViewportForge digital timing",Width=1120,Height=680,Content=status};status.Text="Preparing immutable digital events...";
  Window.Opened+=(_,_)=>{loading=LoadAsync();if(options.Mcp)automation=McpAsync();if(options.Smoke)smoke=SmokeAsync();};
  // Keep the dispatcher alive until cancelled publication/MCP/smoke continuations drain.
  // Worker tasks never await this handler, so closing does not introduce a task cycle.
  Window.Closed+=async(_,_)=>
  {
   if(closed)return;closed=true;stop.Cancel();
   try
   {
    if(gpu is not null)gpu.StateChanged-=Update;if(skia is not null)skia.StateChanged-=Update;
    gpu?.Dispose();skia?.Dispose();glyphs?.Dispose();owned?.Dispose();
   }
   catch(Exception e){Console.Error.WriteLine(e);Interlocked.Exchange(ref TimingApplication.Failed,1);}
   try
   {
    await Task.WhenAll(loading,automation,smoke);
    if(Environment.GetEnvironmentVariable("VIEWPORTFORGE_SHUTDOWN_TRACE")=="1")Console.Error.WriteLine("Digital shutdown drained");
   }
   catch(Exception e){Console.Error.WriteLine(e);Interlocked.Exchange(ref TimingApplication.Failed,1);}
   finally{stop.Dispose();desktop.Shutdown(TimingApplication.Failed!=0?1:0);}
  };
 }
 private async Task LoadAsync()
 {
  try
  {
   var built=await Task.Run(()=>
   {
    stop.Token.ThrowIfCancellationRequested();IDigitalSource source;
    if(options.Mapped is {} path)
    {
     using var f=File.OpenRead(path);if(f.Length==0||f.Length%32!=0||f.Length/32>1000000000)throw new ArgumentException("Canonical mapped input requires1..1b32byte records");
     f.Seek(-32,SeekOrigin.End);Span<byte> tick=stackalloc byte[8];f.ReadExactly(tick);long last=BinaryPrimitives.ReadInt64LittleEndian(tick);
     if(Environment.GetEnvironmentVariable("VIEWPORTFORGE_SHUTDOWN_TRACE")=="1")Console.Error.WriteLine("Digital mapped load started");
     source=new MappedDigitalSource(path,f.Length/32,options.Width,last);
    }
    else
    {
     var events=new DigitalEvent[options.Count];ulong mask=options.Width==64?ulong.MaxValue:(1UL<<options.Width)-1;
     for(int i=0;i<events.Length;i++){if((i&4095)==0)stop.Token.ThrowIfCancellationRequested();var value=i%31==0?new DigitalValue(0,mask,0):i%37==0?new DigitalValue(0,0,mask):new DigitalValue((ulong)i&mask,0,0);events[i]=new(long.MinValue+1000000L+i*10L,value);}
     source=new DigitalEventSource(events,options.Width,events[^1].Tick+9);
    }
    try{return(source,index:new DigitalEnvelopeIndex(source));}catch{source.Dispose();throw;}
   },stop.Token).ConfigureAwait(false);
   using var pending=new Publication(built.source);
   await Dispatcher.UIThread.InvokeAsync(()=>{if(pending.Take() is {} source){if(closed||stop.IsCancellationRequested){source.Dispose();return;}try{Install(source,built.index);}catch{source.Dispose();throw;}}}).GetTask().WaitAsync(stop.Token).ConfigureAwait(false);
  }
  catch(OperationCanceledException)when(stop.IsCancellationRequested){}
  catch(Exception e){Fail(e);}
 }
 private sealed class Publication(IDigitalSource source):IDisposable{private IDigitalSource? value=source;internal IDigitalSource? Take()=>Interlocked.Exchange(ref value,null);public void Dispose()=>Interlocked.Exchange(ref value,null)?.Dispose();}
 private void Install(IDigitalSource source,DigitalEnvelopeIndex index)
 {
  owned=source;controller=new(index);glyphs=new();
  try
  {
   skia=options.Gpu?null:new(controller);gpu=options.Gpu?new(controller):null;
   if(gpu is not null)gpu.StateChanged+=Update;else skia!.StateChanged+=Update;
   var panel=new DockPanel{Background=new SolidColorBrush(Color.FromRgb(10,16,24))};
   var help=new TextBlock{Margin=new(8),TextWrapping=TextWrapping.NoWrap,Text="Wheel: time zoom • middle/right drag: pan • click: A • Ctrl-click: B • Shift-drag: A/B • Alt: snap • R: fit • Ctrl+Z/Y: history • values distinguish0/1/X/Z"};
   var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Margin=new(8)};
   foreach(var action in new[]{ViewportAction.Reset,ViewportAction.Undo,ViewportAction.Redo,ViewportAction.ClearCursor}){var b=new Button{Content=action.ToString()};b.Click+=(_,_)=>{Execute(new(action,default));Update(null,EventArgs.Empty);};buttons.Children.Add(b);}
   // Detach the loading control before reparenting it into the completed layout.
   Window.Content=null;
   foreach(Control c in new Control[]{help,buttons,status}){DockPanel.SetDock(c,Dock.Top);panel.Children.Add(c);}panel.Children.Add((Control?)gpu??skia!);Window.Content=panel;Update(null,EventArgs.Empty);
  }
  catch{gpu?.Dispose();skia?.Dispose();glyphs.Dispose();throw;}
 }
 private ViewportOutcome Execute(ViewportCommand c)=>gpu?.Execute(c)??skia!.Execute(c);
 private void Update(object? sender,EventArgs args)
 {
  if(closed||controller is null)return;var c=controller;
  if(gpu is{LastStatus:RenderStatus.DeviceLost or RenderStatus.InvalidInput}){ready.TrySetException(new InvalidOperationException(gpu.LastFailure));return;}
  if(labelsRevision!=c.Revision&&c.Width>1&&c.Height>1)
  {
   string inspect="Inspection: no held value / outside source";
   if(c.InspectCursor() is {} at){Span<char> binary=stackalloc char[64];at.Value.TryFormatBinary(owned!.Width,binary,out int n);inspect=$"Tick {at.Tick}: {new string(binary[..n])}";}
   TextLabel[] labels=[new($"Ticks {owned!.FirstTick} .. {owned.LastTick}; width {owned.Width}; white known / green activity / orange X / blue Z",8,5),new($"View start {c.ViewStart}; span {c.ViewSpan} ticks",8,30),new($"A={c.CursorA?.ToString()??"unset"}; B={c.CursorB?.ToString()??"unset"}; delta={c.MeasurementDelta?.ToString()??"unset"} ticks",8,55),new(inspect,8,Math.Max(80,c.Height-30))];
   if(glyphs!.TryPrepareLabels(labels,16,out var text)!=TextStatus.Success||text is null)throw new InvalidOperationException("Digital labels rejected");using(text){if(gpu is not null)gpu.SetTextFrame(text);else skia!.SetTextFrame(text);}labelsRevision=c.Revision;
   status.Text=$"Events {owned.Count:N0}; revision {c.Revision}; physical {c.Width}x{c.Height}; CPU preparation {c.PreparationMilliseconds:G5}ms; tick units are caller-defined";
  }
  bool drawn=gpu?.Backend is {} backend?backend.Statistics.Submitted>0&&backend.Statistics.Completed>=backend.Statistics.Submitted:skia!.RenderedRevision is {} revision&&revision>=c.Revision;
  if(c.PreparedFrames>0&&drawn&&c.Width>1&&c.Height>1)ready.TrySetResult();
 }
 private async Task McpAsync()
 {
  try
  {
   await ready.Task.WaitAsync(TimeSpan.FromMinutes(3),stop.Token);if(Environment.GetEnvironmentVariable("VIEWPORTFORGE_SHUTDOWN_TRACE")=="1")Console.Error.WriteLine("Digital MCP admitted");var bytes=new ArrayBufferWriter<byte>();using(var w=new Utf8JsonWriter(bytes))DigitalCommandJson.ListTools(w);using var doc=JsonDocument.Parse(bytes.WrittenMemory);
   await ViewportMcpHost.RunAsync(Console.OpenStandardInput(),Console.OpenStandardOutput(),async(name,args,token)=>await Dispatcher.UIThread.InvokeAsync(()=>
   {
    var output=new ArrayBufferWriter<byte>();ViewportOutcome outcome;using(var w=new Utf8JsonWriter(output))outcome=DigitalCommandJson.Execute(controller!,name,args,w);
    if(outcome==ViewportOutcome.Success&&name=="timing.resize")
    {
     var view=(Control?)gpu??skia!;Window.Width+=(controller!.Width-view.Bounds.Width*Window.RenderScaling)/Window.RenderScaling;Window.Height+=(controller.Height-view.Bounds.Height*Window.RenderScaling)/Window.RenderScaling;
    }
    if(gpu is not null)gpu.Execute(new(ViewportAction.Resize,new(controller!.Width,controller.Height)));else skia!.Refresh();Update(null,EventArgs.Empty);using var result=JsonDocument.Parse(output.WrittenMemory);return result.RootElement.Clone();
   }).GetTask().WaitAsync(token),doc.RootElement,stop.Token);
  }
  catch(OperationCanceledException)when(stop.IsCancellationRequested){}catch(Exception e){Fail(e);}finally{if(!closed)Dispatcher.UIThread.Post(Window.Close);}
 }
 private async Task SmokeAsync()
 {
  try
  {
   await ready.Task.WaitAsync(TimeSpan.FromMinutes(3),stop.Token);int oldWidth=0;ulong revision=0;
   await Dispatcher.UIThread.InvokeAsync(()=>
   {
    var c=controller!;oldWidth=c.Width;if(owned!.Count<1)throw new InvalidOperationException("No digital data");
    if(c.ViewSpan>1&&Execute(new(ViewportAction.Zoom,new(c.Width/2.0,0),2))!=ViewportOutcome.Success)throw new InvalidOperationException("Zoom rejected");
    Execute(new(ViewportAction.Select,new(c.Width*.25,0)));Execute(new(ViewportAction.ToggleSelect,new(c.Width*.75,0)));if(c.MeasurementDelta is null)throw new InvalidOperationException("Measurements absent");
    Execute(new(ViewportAction.MoveCursor,new(c.Width/2.0,c.Height/2.0)));if(c.InspectCursor() is null)throw new InvalidOperationException("No held inspection");
    Execute(new(ViewportAction.Undo,default));Execute(new(ViewportAction.Redo,default));Execute(new(ViewportAction.Reset,default));revision=c.Revision;Window.Width+=73;Window.Height+=41;
   });
   await WaitFrameAsync(()=>controller!.Width!=oldWidth&&(gpu?.Backend is {} b?b.Statistics.Completed>=b.Statistics.Submitted&&b.PresentationStatistics.Completed>=2:skia!.RenderedRevision>=revision));
   await Dispatcher.UIThread.InvokeAsync(()=>{Console.WriteLine($"Digital smoke PASS: events={owned!.Count}; bits={owned.Width}; first={owned.FirstTick}; last={owned.LastTick}; renderer={(gpu is null?"Skia":gpu.Backend!.AdapterDescription)}; physical={controller!.Width}x{controller.Height}; prepared={controller.PreparedFrames}; glyphs={glyphs!.Count}; display-latency=unmeasured");Window.Close();});
  }
  catch(OperationCanceledException)when(stop.IsCancellationRequested){}catch(Exception e){Fail(e);}
 }
 private async Task WaitFrameAsync(Func<bool> condition)
 {
  var changed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);EventHandler handler=(_,_)=>{if(condition())changed.TrySetResult();};
  await Dispatcher.UIThread.InvokeAsync(()=>{if(gpu is not null)gpu.StateChanged+=handler;else skia!.StateChanged+=handler;handler(null,EventArgs.Empty);});
  try{await changed.Task.WaitAsync(TimeSpan.FromSeconds(30),stop.Token);}finally{if(!closed)await Dispatcher.UIThread.InvokeAsync(()=>{if(gpu is not null)gpu.StateChanged-=handler;else skia!.StateChanged-=handler;});}
 }
 private void Fail(Exception e){Console.Error.WriteLine(e);Interlocked.Exchange(ref TimingApplication.Failed,1);if(!closed)Dispatcher.UIThread.Post(Window.Close);}
}
