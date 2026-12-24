using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Waveforms;
using Xunit;
namespace ViewportForge.WaveformTests;
public sealed class DigitalControllerTests
{
 [Fact] public void FullSignedExtentUsesExactRatios()
 {
  using var source=new DigitalEventSource([new(long.MinValue,new(0,0,0)),new(long.MaxValue,new(1,0,0))],1,long.MaxValue);
  var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));
  Assert.Equal((Int128)ulong.MaxValue+1,c.ViewSpan);
  Assert.Equal(long.MinValue,c.PixelToTick(0)); Assert.Equal(0,c.PixelToTick(640));
  Assert.Equal(1280,c.TickToPixel(long.MaxValue));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Select,new(0,1))));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.ToggleSelect,new(640,1))));
  Assert.Equal((Int128)long.MaxValue+1,c.MeasurementDelta);
 }
 [Fact] public void OneTickAndFailedCommandsPreserveState()
 {
  using var s=new DigitalEventSource([new(long.MaxValue,new(0,1,0))],1,long.MaxValue);
  var c=new DigitalWaveformController(new DigitalEnvelopeIndex(s));
  Assert.Equal(long.MaxValue,c.PixelToTick(1279.999));
  Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.Pan,new(-1280,0))));
  Assert.Equal(long.MaxValue,c.ViewStart); Assert.Equal(ViewportOutcome.HistoryEmpty,c.Execute(new(ViewportAction.Undo,default)));
 }
 [Fact] public void GeometryBudgetIncludesBothMeasurementsAndInspection()
 {
  using var source=new DigitalEventSource([new(0,new(0,1,2))],2,10000);
  var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));
  c.Execute(new(ViewportAction.Resize,new(8192,1)));c.Execute(new(ViewportAction.Select,new(0,0)));c.Execute(new(ViewportAction.ToggleSelect,new(8191,0)));c.Execute(new(ViewportAction.MoveCursor,new(50,0)));
  var output=new ViewportForge.Core.Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int count));Assert.InRange(count,1,32768);Assert.All(output.Take(count),p=>Assert.True(p.IsValid));
 }
 [Fact] public void AdjacentTicksSurviveRebasingAndMeasurementUndo()
 {
  using var source=new DigitalEventSource([new(long.MinValue,new(0,0,0)),new(long.MinValue+1,new(1,0,0))],1,long.MinValue+1);
  var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));
  c.Execute(new(ViewportAction.Select,new(0,1)));c.Execute(new(ViewportAction.ToggleSelect,new(640,1)));
  Assert.Equal((Int128)1,c.MeasurementDelta);Assert.Equal(640,c.TickToPixel(long.MinValue+1));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Undo,default)));Assert.Null(c.CursorB);
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Redo,default)));Assert.Equal((Int128)1,c.MeasurementDelta);
 }
 [Fact] public void QuantizedCoordinatesMatchIndependentBigIntegerOracle()
 {
  using var source=new DigitalEventSource([new(long.MinValue,new(0,0,0))],1,long.MaxValue);
  var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));var random=new Random(72519);
  for(int i=0;i<4000;i++){long q=random.NextInt64(1280*1024);double x=(q+.25)/1024;var expected=(System.Numerics.BigInteger)long.MinValue+((System.Numerics.BigInteger.One<<64)*q)/(1280*1024);Assert.Equal((long)expected,c.PixelToTick(x));}
  Assert.Throws<ArgumentOutOfRangeException>(()=>c.PixelToTick(double.NaN));Assert.Throws<ArgumentOutOfRangeException>(()=>c.PixelToTick(1280));
 }
 [Fact] public void PulseInsidePixelProducesActivityEvenWithEqualEndpoints()
 {
  using var source=new DigitalEventSource([new(0,new(0,0,0)),new(20,new(1,0,0)),new(21,new(0,0,0))],1,100000);
  var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));var output=new ViewportForge.Core.Primitive[32768];Assert.True(c.TryWritePrimitives(output,out var n));
  Assert.Contains(output.Take(n),p=>p.Geometry.X<1&&p.Geometry.X==p.Geometry.Z&&Math.Min(p.Geometry.Y,p.Geometry.W)==180&&Math.Max(p.Geometry.Y,p.Geometry.W)==540);
 }
 [Fact] public void CachedPublicationAllocatesZeroAndCapacityFailureDoesNotWrite()
 {
  using var source=new DigitalEventSource([new(0,new(0,0,0)),new(10,new(1,0,0))],1,100);
  var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));var output=new ViewportForge.Core.Primitive[32768];c.TryWritePrimitives(output,out _);long prepared=c.PreparedFrames;
  for(int i=0;i<10;i++)Measure(c,output,false);Assert.Equal(0,Measure(c,output,false));Assert.True(Measure(c,output,true)>0);Assert.Equal(prepared,c.PreparedFrames);
  var sentinel=ViewportForge.Core.Primitive.Rectangle(1,1,1,1,System.Numerics.Vector4.One,new(0,0,100,100));var small=new[]{sentinel};Assert.False(c.TryWritePrimitives(small,out int n));Assert.Equal(0,n);Assert.Equal(sentinel,small[0]);
 }
 private static object? escape;
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 private static long Measure(DigitalWaveformController c,ViewportForge.Core.Primitive[] output,bool control){long before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<100;i++)c.TryWritePrimitives(output,out _);if(control)escape=new byte[128];return GC.GetAllocatedBytesForCurrentThread()-before;}
 [Fact] public void JsonUsesStringTicksAndFourStatesAndRejectsMalformedAtomically()
 {
  using var source=new DigitalEventSource([new(long.MaxValue-10,new(1,2,4))],4,long.MaxValue);var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));c.Execute(new(ViewportAction.MoveCursor,new(0,1)));
  using var arguments=System.Text.Json.JsonDocument.Parse("{\"x\":0,\"y\":1,\"extra\":true}");using var stream=new MemoryStream();using(var writer=new System.Text.Json.Utf8JsonWriter(stream))Assert.Equal(ViewportOutcome.InvalidInput,DigitalCommandJson.Execute(c,"timing.select",arguments.RootElement,writer));
  using var result=System.Text.Json.JsonDocument.Parse(stream.ToArray());Assert.Equal((long.MaxValue-10).ToString(),result.RootElement.GetProperty("viewStart").GetString());Assert.Equal("0ZX1",result.RootElement.GetProperty("inspection").GetProperty("value").GetString());Assert.Null(c.CursorA);Assert.Equal(13,DigitalCommandJson.Commands.Length);
 }
 [Fact] public void PanZoomHistoryAndOwnerConfinement()
 {
  using var source=new DigitalEventSource([new(0,new(0,0,0))],1,10000);var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Zoom,new(0,1),2)));Assert.Equal((Int128)5000,c.ViewSpan);
  for(int i=0;i<40;i++)Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Pan,new(-1,0))));
  for(int i=0;i<32;i++)Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Undo,default)));Assert.Equal(ViewportOutcome.HistoryEmpty,c.Execute(new(ViewportAction.Undo,default)));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Reset,default)));Assert.Equal((Int128)10001,c.ViewSpan);
  Exception? error=null;var t=new Thread(()=>{try{c.Execute(new(ViewportAction.Reset,default));}catch(Exception e){error=e;}});t.Start();t.Join();Assert.IsType<InvalidOperationException>(error);
 }
 [Fact] public void ExtremeZoomCannotWrapIntoAcceptedCamera()
 {
  using var source=new DigitalEventSource([new(long.MinValue,new(0,0,0))],1,long.MaxValue);var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));
  foreach(double f in new[]{0d,-1d,double.NaN,double.PositiveInfinity,double.Epsilon,1e-18,1e-14,1e30}){Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.Zoom,new(1279,1),f)));Assert.Equal(long.MinValue,c.ViewStart);Assert.Equal((Int128)ulong.MaxValue+1,c.ViewSpan);}
 }
 [Fact] public void BoxesInspectionAndSnappingRespectExactTicks()
 {
  using var source=new DigitalEventSource([new(100,new(0,0,0)),new(120,new(1,0,0)),new(160,new(0,1,0))],1,199);var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.BoxSelect,new(128,1),End:new(768,10))));Assert.Equal(110,c.CursorA);Assert.Equal(160,c.CursorB);
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.BoxZoom,new(128,1),End:new(768,10))));Assert.Equal(110,c.ViewStart);Assert.Equal((Int128)50,c.ViewSpan);
  c.Execute(new(ViewportAction.MoveCursor,new(256,5)));Assert.Equal(120,c.InspectCursor()!.Value.Tick);Assert.Equal(1UL,c.InspectCursor()!.Value.Value.Ones);
  c.Execute(new(ViewportAction.SnapCursor,new(200,5)));Assert.Equal(256,c.CursorPosition.X);
  c.Execute(new(ViewportAction.ClearCursor,default));Assert.Null(c.InspectCursor());
  c.Execute(new(ViewportAction.MoveCursor,new(-1,5)));Assert.Null(c.InspectCursor());
  Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.SnapCursor,new(-1,5))));
  Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.BoxZoom,new(1,1))));
  Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.BoxZoom,new(1,1),End:new(1,2))));
  Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.Resize,new(.5,2))));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Resize,new(0,0))));Assert.Throws<ArgumentOutOfRangeException>(()=>c.PixelToTick(0));Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.Pan,new(1,0))));var output=new ViewportForge.Core.Primitive[1];Assert.True(c.TryWritePrimitives(output,out int n));Assert.Equal(0,n);
 }
 [Theory]
 [InlineData(1)]
 [InlineData(8)]
 public void DetailedTransitionsHaveExactPhysicalEdges(int width)
 {
  using var source=new DigitalEventSource([new(0,new(0,0,0)),new(10,new(1,0,0))],width,19);var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(100,100)));
  var primitives=new ViewportForge.Core.Primitive[32768];Assert.True(c.TryWritePrimitives(primitives,out int n));
  if(width==1)Assert.Contains(primitives.Take(n),p=>p.Parameters.X==2&&p.Geometry==new System.Numerics.Vector4(50,75,50,25));
  else {Assert.Contains(primitives.Take(n),p=>p.Parameters.X==2&&p.Geometry.X<50&&p.Geometry.Z>50&&p.Geometry.Y!=p.Geometry.W);Assert.Contains(primitives.Take(n),p=>p.Parameters.X==2&&p.Geometry.X<50&&p.Geometry.Z>50&&p.Geometry.Y>p.Geometry.W);}
 }
 [Fact] public void OverviewMarksTransitionsExactlyAtBinStart()
 {
  var events=Enumerable.Range(0,8191).Select(i=>new DigitalEvent(i,new((ulong)(i%2),0,0))).ToArray();using var source=new DigitalEventSource(events,8,8190);var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(8192,100)));var output=new ViewportForge.Core.Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));Assert.True(output.Take(n).Count(p=>p.Color==new System.Numerics.Vector4(.2f,.85f,.55f,1))>=8190);
 }
 [Fact] public void BothFourStateMarkersIntersectOnePixelHighClip()
 {
  using var source=new DigitalEventSource([new(0,new(0,1,2))],2,10);var c=new DigitalWaveformController(new DigitalEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(100,1)));var output=new ViewportForge.Core.Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));foreach(var color in new[]{new System.Numerics.Vector4(1,.6f,.1f,1),new System.Numerics.Vector4(.3f,.6f,1,1)})Assert.Contains(output.Take(n),p=>p.Parameters.X==0&&p.Color==color&&p.Geometry.Y<1&&p.Geometry.Y+p.Geometry.W>0);
 }
}