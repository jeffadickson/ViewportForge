using System.Numerics;
using System.Text.Json;
using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Waveforms;
using Xunit;
namespace ViewportForge.WaveformTests;
/// <summary>Boundary and wire-contract assertions selected from actual mutation survivors.</summary>
public sealed class DigitalBoundaryTests
{
 private static DigitalEventSource Source()=>new([new(0,new(0,0,0)),new(2500,new(1,0,0)),new(7500,new(0,1,0))],1,9999);
 [Theory]
 [InlineData(-1,100)] [InlineData(100,-1)] [InlineData(8193,100)] [InlineData(100,8193)]
 [InlineData(100,.5)] [InlineData(.5,100)] [InlineData(double.NaN,100)] [InlineData(100,double.PositiveInfinity)]
 public void ResizeRejectsEachMalformedAxisAtomically(double x,double y)
 {
  using var s=Source();var c=new DigitalWaveformController(new(s));ulong revision=c.Revision;
  Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.Resize,new(x,y))));Assert.Equal(1280,c.Width);Assert.Equal(720,c.Height);Assert.Equal(revision,c.Revision);Assert.Equal(ViewportOutcome.HistoryEmpty,c.Execute(new(ViewportAction.Undo,default)));
 }
 [Fact] public void SingleAxisResizeAndExactUpperLimitsPublishOnlyOnChange()
 {
  using var s=Source();var c=new DigitalWaveformController(new(s));Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Resize,new(1280,8192))));Assert.Equal(8192,c.Height);Assert.Equal(1UL,c.Revision);
  c.Execute(new(ViewportAction.Resize,new(8192,8192)));Assert.Equal(8192,c.Width);Assert.Equal(2UL,c.Revision);c.Execute(new(ViewportAction.Resize,new(8192,8192)));Assert.Equal(2UL,c.Revision);
 }
 [Theory]
 [InlineData(1,2450)] [InlineData(-1,2550)] [InlineData(0.0009765625,2500)] [InlineData(-0.0009765625,2501)]
 public void PanFloorsSignedExactRatios(double delta,long expected)
 {
  using var s=Source();var c=new DigitalWaveformController(new(s));c.Execute(new(ViewportAction.Resize,new(100,100)));c.Execute(new(ViewportAction.Zoom,new(50,1),2));Assert.Equal(2500,c.ViewStart);Assert.Equal((Int128)5000,c.ViewSpan);
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Pan,new(delta,0))));Assert.Equal(expected,c.ViewStart);Assert.Equal((Int128)5000,c.ViewSpan);
 }
 [Fact] public void BinaryZoomAndHistoryPreserveExactAnchorAndSelections()
 {
  using var s=Source();var c=new DigitalWaveformController(new(s));c.Execute(new(ViewportAction.Resize,new(100,100)));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Zoom,new(25,1),1.5)));Assert.Equal(834,c.ViewStart);Assert.Equal((Int128)6666,c.ViewSpan);
  c.Execute(new(ViewportAction.Select,new(0,0)));c.Execute(new(ViewportAction.ToggleSelect,new(99,0)));Assert.Equal(834,c.CursorA);Assert.Equal(7433,c.CursorB);Assert.Equal((Int128)6599,c.MeasurementDelta);
  ulong r=c.Revision;Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.Pan,new(1e7,0))));Assert.Equal(r,c.Revision);
  c.Execute(new(ViewportAction.Undo,default));Assert.Null(c.CursorB);Assert.Equal(834,c.CursorA);c.Execute(new(ViewportAction.Redo,default));Assert.Equal(7433,c.CursorB);
  c.Execute(new(ViewportAction.Reset,default));Assert.Equal(0,c.ViewStart);Assert.Equal((Int128)10000,c.ViewSpan);Assert.Null(c.MeasurementDelta);Assert.Null(c.CursorA);Assert.Null(c.CursorB);
 }
 [Fact] public void PublicReadAndWriteOperationsRequireTheOwnerThread()
 {
  using var s=Source();var c=new DigitalWaveformController(new(s));var calls=new Action[]{()=>c.PixelToTick(0),()=>c.TickToPixel(0),()=>c.InspectCursor(),()=>c.TryWritePrimitives(new Primitive[1],out _)};
  foreach(var call in calls){Exception? error=null;var thread=new Thread(()=>{try{call();}catch(Exception e){error=e;}});thread.Start();thread.Join();Assert.IsType<InvalidOperationException>(error);}
 }
 [Theory]
 [InlineData(ViewportAction.Select)] [InlineData(ViewportAction.ToggleSelect)] [InlineData(ViewportAction.Zoom)] [InlineData(ViewportAction.SnapCursor)]
 public void PointerDependentOperationsRejectEachOutsideEdge(ViewportAction action)
 {
  using var s=Source();var c=new DigitalWaveformController(new(s));foreach(var point in new[]{new WorldPoint(-.001,0),new WorldPoint(0,-.001),new WorldPoint(1280,0),new WorldPoint(0,720),new WorldPoint(double.NaN,0),new WorldPoint(0,double.NaN)}){Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(action,point,2)));Assert.Equal(0UL,c.Revision);}
 }
 [Fact] public void SnapTieChoosesRightAndMoveReplacesExactSnappedTick()
 {
  using var s=new DigitalEventSource([new(0,default),new(20,new(1,0,0))],1,99);var c=new DigitalWaveformController(new(s));c.Execute(new(ViewportAction.Resize,new(100,100)));c.Execute(new(ViewportAction.SnapCursor,new(10,2)));Assert.Equal(20,c.InspectCursor()!.Value.Tick);Assert.Equal(20,c.CursorPosition.X);
  c.Execute(new(ViewportAction.MoveCursor,new(10,2)));Assert.Equal(10,c.InspectCursor()!.Value.Tick);c.Execute(new(ViewportAction.ClearCursor,default));ulong revision=c.Revision;c.Execute(new(ViewportAction.ClearCursor,default));Assert.Equal(revision,c.Revision);Assert.False(c.CursorVisible);
 }
 [Fact] public void DetailedFourStatesHaveDistinctLevelsColorsAndExactHeldIntervals()
 {
  using var s=new DigitalEventSource([new(0,default),new(10,new(1,0,0)),new(20,new(0,1,0)),new(30,new(0,0,1))],1,39);var c=new DigitalWaveformController(new(s));c.Execute(new(ViewportAction.Resize,new(400,100)));var p=new Primitive[32768];Assert.True(c.TryWritePrimitives(p,out int n));
  foreach(var expected in new[]{new Vector4(0,75,100,75),new Vector4(100,25,200,25),new Vector4(200,50,300,50),new Vector4(300,50,400,50)})Assert.Contains(p.Take(n),v=>v.Parameters.X==2&&v.Geometry==expected);
  Assert.Contains(p.Take(n),v=>v.Geometry==new Vector4(200,50,300,50)&&v.Color==new Vector4(1,.6f,.1f,1));Assert.Contains(p.Take(n),v=>v.Geometry==new Vector4(300,50,400,50)&&v.Color==new Vector4(.3f,.6f,1,1));
 }
 [Fact] public void DetailedBusClipsAtCameraBoundariesWithoutInventingPrehistory()
 {
  using var s=new DigitalEventSource([new(-100,new(0,1,2)),new(0,new(4,0,0)),new(100,new(0,0,0))],3,199);var c=new DigitalWaveformController(new(s));c.Execute(new(ViewportAction.Resize,new(400,100)));c.Execute(new(ViewportAction.Zoom,new(200,1),3));Assert.Equal(0,c.ViewStart);var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));Assert.All(output.Take(n),p=>Assert.True(p.IsValid));Assert.All(output.Take(n),p=>{Assert.InRange(p.Geometry.X,0,400);Assert.InRange(p.Geometry.Z,0,400);});Assert.DoesNotContain(output.Take(n),p=>p.Color==new Vector4(1,.6f,.1f,1)||p.Color==new Vector4(.3f,.6f,1,1));
 }
 [Fact] public void EveryStableToolIsDiscoverableAndSuccessfulWireStateRetainsExactStrings()
 {
  using var source=Source();var c=new DigitalWaveformController(new(source));string[] names=["pan","zoom","select","reset","undo","redo","resize","boxZoom","boxSelect","toggleSelect","moveCursor","snapCursor","clearCursor"];
  Assert.Equal(names.Select(n=>"timing."+n),DigitalCommandJson.Commands.ToArray().Select(m=>m.Identifier));
  using var toolStream=new MemoryStream();using(var w=new Utf8JsonWriter(toolStream))DigitalCommandJson.ListTools(w);using var tools=JsonDocument.Parse(toolStream.ToArray());Assert.Equal(13,tools.RootElement.GetArrayLength());
  var states=new[]{("timing.resize","{\"width\":100,\"height\":100}"),("timing.zoom","{\"x\":50,\"y\":1,\"factor\":2}"),("timing.pan","{\"x\":1,\"y\":0}"),("timing.select","{\"x\":0,\"y\":0}"),("timing.toggleSelect","{\"x\":50,\"y\":0}"),("timing.moveCursor","{\"x\":50,\"y\":0}"),("timing.snapCursor","{\"x\":50,\"y\":0}"),("timing.clearCursor","{}"),("timing.boxSelect","{\"x\":0,\"y\":0,\"endX\":50,\"endY\":10}"),("timing.boxZoom","{\"x\":0,\"y\":0,\"endX\":50,\"endY\":10}"),("timing.undo","{}"),("timing.redo","{}"),("timing.reset","{}")};
  foreach(var(name,json) in states){using var args=JsonDocument.Parse(json);using var stream=new MemoryStream();using(var w=new Utf8JsonWriter(stream))Assert.Equal(ViewportOutcome.Success,DigitalCommandJson.Execute(c,name,args.RootElement,w));using var result=JsonDocument.Parse(stream.ToArray());var r=result.RootElement;Assert.Equal("Success",r.GetProperty("outcome").GetString());Assert.Equal(c.Revision,r.GetProperty("revision").GetUInt64());Assert.Equal(c.Source.Count,r.GetProperty("count").GetInt64());Assert.Equal(c.ViewStart.ToString(),r.GetProperty("viewStart").GetString());Assert.Equal(c.ViewSpan.ToString(),r.GetProperty("viewSpan").GetString());Assert.Equal("0",r.GetProperty("firstTick").GetString());Assert.Equal("9999",r.GetProperty("lastTick").GetString());Assert.Equal(1,r.GetProperty("bitWidth").GetInt32());Assert.Equal(100,r.GetProperty("width").GetInt32());Assert.Equal(100,r.GetProperty("height").GetInt32());Assert.Equal(c.CursorVisible,r.GetProperty("cursorVisible").GetBoolean());Assert.Equal(c.CursorPosition.X,r.GetProperty("cursor").GetProperty("x").GetDouble());Assert.Equal(c.CursorPosition.Y,r.GetProperty("cursor").GetProperty("y").GetDouble());Assert.Equal(c.PreparedFrames,r.GetProperty("preparedFrames").GetInt64());Assert.Equal(c.PreparationMilliseconds,r.GetProperty("cpuPreparationMilliseconds").GetDouble());Assert.Equal(c.CursorA?.ToString(),r.GetProperty("cursorA").GetString());Assert.Equal(c.CursorB?.ToString(),r.GetProperty("cursorB").GetString());Assert.Equal(c.MeasurementDelta?.ToString(),r.GetProperty("measurementDelta").GetString());}
 }
 [Theory]
 [InlineData("timing.unknown","{}")] [InlineData("timing.select","[]")] [InlineData("timing.select","{\"x\":\"1\",\"y\":0}")] [InlineData("timing.select","{\"x\":1}")] [InlineData("timing.reset","{\"x\":0}")] [InlineData("timing.resize","{\"x\":1,\"y\":1,\"extra\":0}")] [InlineData("timing.zoom","{\"x\":1,\"y\":1,\"value\":0}")]
 public void MalformedJsonCannotPublishPartialState(string name,string json)
 {
  using var s=Source();var c=new DigitalWaveformController(new(s));using var args=JsonDocument.Parse(json);using var stream=new MemoryStream();using(var w=new Utf8JsonWriter(stream))Assert.Equal(ViewportOutcome.InvalidInput,DigitalCommandJson.Execute(c,name,args.RootElement,w));Assert.Equal(0UL,c.Revision);Assert.Null(c.CursorA);Assert.Equal(0,c.ViewStart);Assert.Equal((Int128)10000,c.ViewSpan);
 }
 [Theory]
 [InlineData(ViewportAction.Pan)]
 [InlineData(ViewportAction.Zoom)]
 [InlineData(ViewportAction.BoxZoom)]
 [InlineData(ViewportAction.Reset)]
 [InlineData(ViewportAction.Undo)]
 [InlineData(ViewportAction.Redo)]
 [InlineData(ViewportAction.Resize)]
 public void CameraMutationClearsSnappedOverrideWithoutChangingMeasurements(ViewportAction action)
 {
  using var s=new DigitalEventSource([new(0,default),new(200,new(1,0,0)),new(600,default)],1,999);var c=new DigitalWaveformController(new(s));c.Execute(new(ViewportAction.Resize,new(100,100)));c.Execute(new(ViewportAction.Zoom,new(50,1),2));
  c.Execute(new(ViewportAction.Select,new(0,1)));c.Execute(new(ViewportAction.ToggleSelect,new(99,1)));long? a=c.CursorA,b=c.CursorB;
  if(action==ViewportAction.Undo)c.Execute(new(ViewportAction.Pan,new(1,0)));
  if(action==ViewportAction.Redo){c.Execute(new(ViewportAction.Pan,new(1,0)));c.Execute(new(ViewportAction.Undo,default));}
  c.Execute(new(ViewportAction.SnapCursor,new(55,1)));Assert.Equal(600,c.InspectCursor()!.Value.Tick);
  var command=action switch{ViewportAction.Pan=>new ViewportCommand(action,new(1,0)),ViewportAction.Zoom=>new(action,new(50,1),2),ViewportAction.BoxZoom=>new(action,new(10,1),End:new(90,50)),ViewportAction.Resize=>new(action,new(101,100)),_=>new(action,default)};
  Assert.Equal(ViewportOutcome.Success,c.Execute(command));Assert.Equal(c.PixelToTick(c.CursorPosition.X),c.InspectCursor()!.Value.Tick);
  // Reset intentionally clears measurement selection; camera-only mutations retain it.
  if(action is not (ViewportAction.Reset or ViewportAction.Undo)){Assert.Equal(a,c.CursorA);Assert.Equal(b,c.CursorB);}
 }
}