using System.Text.Json;
using ViewportForge.Core;
using ViewportForge.Interaction;
using Xunit;
namespace ViewportForge.InteractionTests;
public sealed class CommandAdapterTests
{
 [Fact] public void DiscoveryAndNamedArgumentsUseTypedCommands()
 {
  using var buffer=new MemoryStream(); using(var writer=new Utf8JsonWriter(buffer)) ViewportCommandJson.ListTools(writer);
  using var tools=JsonDocument.Parse(buffer.ToArray()); Assert.Equal(13,tools.RootElement.GetArrayLength());
  var c=new ViewportController([],new(default,1));
  using var args=JsonDocument.Parse("{\"x\":10,\"y\":20}");
  using var result=new MemoryStream(); using(var writer=new Utf8JsonWriter(result)) Assert.Equal(ViewportOutcome.Success,ViewportCommandJson.Execute(c,"viewport.pan",args.RootElement,writer));
  Assert.Equal(new WorldPoint(-10,-20),c.Camera.Origin);
 }
 [Theory] [InlineData("{\"x\":1}")] [InlineData("{\"x\":1,\"y\":2,\"bad\":0}")] [InlineData("{\"x\":1,\"x\":2,\"y\":3}")] [InlineData("[]")] [InlineData("{\"x\":\"1\",\"y\":2}")]
 public void MalformedArgumentsPreserveState(string json)
 {
  var c=new ViewportController([],new(default,1)); using var args=JsonDocument.Parse(json); using var output=new MemoryStream(); using var writer=new Utf8JsonWriter(output);
  Assert.Equal(ViewportOutcome.InvalidInput,ViewportCommandJson.Execute(c,"viewport.pan",args.RootElement,writer)); Assert.Equal(0UL,c.Revision);
 }
 [Fact] public void EveryDiscoveredSchemaDispatchesAndReportsCompleteState()
 {
  using var discovery=new MemoryStream(); using(var w=new Utf8JsonWriter(discovery))ViewportCommandJson.ListTools(w);
  using var tools=JsonDocument.Parse(discovery.ToArray());
  foreach(var tool in tools.RootElement.EnumerateArray())
  {
   var name=tool.GetProperty("name").GetString()!; var schema=tool.GetProperty("inputSchema");
   Assert.Equal("object",schema.GetProperty("type").GetString()); Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
   using var arguments=new MemoryStream(); using(var w=new Utf8JsonWriter(arguments))
   {
    w.WriteStartObject(); foreach(var parameter in schema.GetProperty("required").EnumerateArray())
    {
     var key=parameter.GetString()!; Assert.True(schema.GetProperty("properties").TryGetProperty(key,out _));
     w.WriteNumber(key,key is "endX" or "endY"?40:key is "width" or "height"?100:key=="factor"?2:10);
    }
    w.WriteEndObject();
   }
   var c=new ViewportController([new(5,10,10,10,10)],new(default,1)); using var a=JsonDocument.Parse(arguments.ToArray()); using var output=new MemoryStream();
   ViewportOutcome outcome; using(var w=new Utf8JsonWriter(output))outcome=ViewportCommandJson.Execute(c,name,a.RootElement,w);
   Assert.Equal(name is "viewport.undo" or "viewport.redo"?ViewportOutcome.HistoryEmpty:ViewportOutcome.Success,outcome);
   using var result=JsonDocument.Parse(output.ToArray()); var state=result.RootElement;
   Assert.Equal(outcome.ToString(),state.GetProperty("outcome").GetString()); Assert.Equal(c.Revision,state.GetProperty("revision").GetUInt64());
   Assert.Equal(c.Camera.Origin.X,state.GetProperty("camera").GetProperty("x").GetDouble()); Assert.Equal(c.Camera.Origin.Y,state.GetProperty("camera").GetProperty("y").GetDouble()); Assert.Equal(c.Camera.Scale,state.GetProperty("camera").GetProperty("scale").GetDouble());
   Assert.Equal(c.Width,state.GetProperty("width").GetInt32()); Assert.Equal(c.Height,state.GetProperty("height").GetInt32()); Assert.Equal(c.SelectedId,state.GetProperty("selectedId").GetInt32()); Assert.Equal(c.SelectedCount,state.GetProperty("selectedCount").GetInt32()); Assert.Equal(c.SelectedCount,state.GetProperty("selectedIds").GetArrayLength());
   Assert.Equal(c.CursorVisible,state.GetProperty("cursorVisible").GetBoolean()); Assert.Equal(c.CursorPosition.X,state.GetProperty("cursor").GetProperty("x").GetDouble()); Assert.Equal(c.CursorPosition.Y,state.GetProperty("cursor").GetProperty("y").GetDouble());
  }
 }
 [Fact] public void UnknownToolAndNonfiniteJsonNumberAreAtomic()
 {
  var c=new ViewportController([],new(default,1));
  foreach(var (tool,json) in new[]{("missing","{}"),("viewport.pan","{\"x\":1e999,\"y\":0}"),("viewport.reset","{\"x\":0}"),("viewport.resize","{\"width\":1.5,\"height\":1}")})
  {
   using var a=JsonDocument.Parse(json); using var output=new MemoryStream(); using var w=new Utf8JsonWriter(output);
   Assert.Equal(ViewportOutcome.InvalidInput,ViewportCommandJson.Execute(c,tool,a.RootElement,w)); Assert.Equal(0UL,c.Revision);
  }
 } [Fact] public void ToolSchemasMatchIndependentNamedArgumentContract()
 {
  string[] names=["viewport.pan","viewport.zoom","viewport.select","viewport.reset","viewport.undo","viewport.redo","viewport.resize","viewport.boxZoom","viewport.boxSelect","viewport.toggleSelect","viewport.moveCursor","viewport.snapCursor","viewport.clearCursor"];
  string[][] parameters=[["x","y"],["x","y","factor"],["x","y"],[],[],[],["width","height"],["x","y","endX","endY"],["x","y","endX","endY"],["x","y"],["x","y"],["x","y"],[]];
  using var stream=new MemoryStream(); using(var writer=new Utf8JsonWriter(stream))ViewportCommandJson.ListTools(writer);
  using var document=JsonDocument.Parse(stream.ToArray()); var tools=document.RootElement; Assert.Equal(names.Length,tools.GetArrayLength());
  for(int i=0;i<names.Length;i++)
  {
   Assert.Equal(names[i],tools[i].GetProperty("name").GetString()); var schema=tools[i].GetProperty("inputSchema");
   Assert.Equal(parameters[i],schema.GetProperty("required").EnumerateArray().Select(p=>p.GetString()));
   Assert.Equal(parameters[i],schema.GetProperty("properties").EnumerateObject().Select(p=>p.Name));
   foreach(var parameter in parameters[i])Assert.Equal(i==6?"integer":"number",schema.GetProperty("properties").GetProperty(parameter).GetProperty("type").GetString());
  }
 }}
