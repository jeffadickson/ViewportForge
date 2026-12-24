using System.Buffers;
using System.Text.Json;
using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Waveforms;
using Xunit;
namespace ViewportForge.WaveformTests;

public sealed class WaveformCommandJsonTests
{
    private static JsonElement Call(WaveformController controller, string name, string json)
    {
        using var args = JsonDocument.Parse(json); var bytes = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(bytes)) WaveformCommandJson.Execute(controller, name, args.RootElement, writer);
        using var result = JsonDocument.Parse(bytes.WrittenMemory); return result.RootElement.Clone();
    }
    [Fact]
    public void DiscoveryAllThirteenSchemasDispatchAndExposeNullableInspection()
    {
        using var source = new UniformAnalogSource([0, double.NaN, 25, -2], 1e-9, 1e12);
        var controller = new WaveformController(new AnalogEnvelopeIndex(source));
        var bytes = new ArrayBufferWriter<byte>(); using (var writer = new Utf8JsonWriter(bytes)) WaveformCommandJson.ListTools(writer);
        using var tools = JsonDocument.Parse(bytes.WrittenMemory);
        Assert.Equal(13, tools.RootElement.GetArrayLength());
        var names = new HashSet<string>();
        foreach (var tool in tools.RootElement.EnumerateArray())
        {
            Assert.True(names.Add(tool.GetProperty("name").GetString()!));
            Assert.StartsWith("waveform.", tool.GetProperty("name").GetString());
            Assert.False(tool.GetProperty("inputSchema").GetProperty("additionalProperties").GetBoolean());
        }
        Assert.Equal(13, WaveformCommandJson.Commands.Length);
        var resize = Call(controller, "waveform.resize", "{\"width\":400,\"height\":300}"); Assert.Equal("Success", resize.GetProperty("outcome").GetString());
        Assert.Equal(1e12, resize.GetProperty("timeOrigin").GetDouble()); Assert.Equal(4, resize.GetProperty("count").GetInt64());
        Assert.Equal(JsonValueKind.Null, resize.GetProperty("sample").ValueKind);
        var unknown = Call(controller, "waveform.moveCursor", "{\"x\":100,\"y\":150}");
        Assert.False(unknown.GetProperty("sample").GetProperty("known").GetBoolean());
        Assert.Equal(JsonValueKind.Null, unknown.GetProperty("sample").GetProperty("value").ValueKind);
        Assert.Equal(1, unknown.GetProperty("sample").GetProperty("index").GetInt64());
        var known = Call(controller, "waveform.select", "{\"x\":200,\"y\":150}");
        Assert.Equal(25, known.GetProperty("sample").GetProperty("value").GetDouble());
        Assert.Equal(2e-9, known.GetProperty("sample").GetProperty("offset").GetDouble());
        Call(controller, "waveform.toggleSelect", "{\"x\":200,\"y\":150}"); Assert.False(controller.CursorVisible);
        Call(controller, "waveform.snapCursor", "{\"x\":201,\"y\":150}"); Assert.Equal(200, controller.CursorPosition.X);
        Call(controller, "waveform.clearCursor", "{}"); Assert.False(controller.CursorVisible);
        Call(controller, "waveform.boxSelect", "{\"x\":100,\"y\":10,\"endX\":300,\"endY\":200}");
        var selected = Call(controller, "waveform.pan", "{\"x\":20,\"y\":10}");
        Assert.Equal(1e-9, selected.GetProperty("selectionStartOffset").GetDouble());
        Assert.InRange(selected.GetProperty("selectionEndOffset").GetDouble(), Math.BitDecrement(3e-9), Math.BitIncrement(3e-9));
        double before = controller.TimeSpan;
        Call(controller, "waveform.zoom", "{\"x\":200,\"y\":150,\"factor\":2}"); Assert.Equal(before / 2, controller.TimeSpan);
        Call(controller, "waveform.undo", "{}"); Assert.Equal(before, controller.TimeSpan);
        Call(controller, "waveform.redo", "{}"); Assert.Equal(before / 2, controller.TimeSpan);
        Call(controller, "waveform.boxZoom", "{\"x\":10,\"y\":10,\"endX\":200,\"endY\":200}"); Assert.True(controller.TimeSpan < before / 2);
        var reset = Call(controller, "waveform.reset", "{}"); Assert.True(reset.GetProperty("following").GetBoolean());
        Assert.Equal(JsonValueKind.Null, reset.GetProperty("selectionStartOffset").ValueKind);
        Assert.Equal(JsonValueKind.Null, reset.GetProperty("selectionEndOffset").ValueKind);
        Assert.Equal(4e-9, reset.GetProperty("timeSpan").GetDouble());
    }
    [Theory]
    [InlineData("waveform.pan", "{}")]
    [InlineData("waveform.pan", "{\"x\":1,\"x\":2,\"y\":0}")]
    [InlineData("waveform.pan", "{\"x\":\"bad\",\"y\":0}")]
    [InlineData("waveform.zoom", "{\"x\":0,\"y\":0,\"factor\":0}")]
    [InlineData("waveform.resize", "{\"width\":400.5,\"height\":200}")]
    [InlineData("waveform.boxZoom", "{\"x\":0,\"y\":0,\"endX\":0,\"endY\":100}")]
    [InlineData("waveform.notRegistered", "{}")]
    public void MalformedAndUnknownOperationsPreserveModel(string name, string json)
    {
        using var source = new UniformAnalogSource([1, 2]); var controller = new WaveformController(new AnalogEnvelopeIndex(source));
        var result = Call(controller, name, json);
        Assert.Equal("InvalidInput", result.GetProperty("outcome").GetString());
        Assert.Equal(0UL, controller.Revision); Assert.True(controller.Following); Assert.False(controller.CursorVisible);
    }
    [Fact]
    public void PublicBoundariesValidateRequiredDependencies()
    {
        using var source = new UniformAnalogSource([1]); var controller = new WaveformController(new AnalogEnvelopeIndex(source));
        using var arguments = JsonDocument.Parse("{}"); using var writer = new Utf8JsonWriter(new MemoryStream());
        Assert.Throws<ArgumentNullException>(() => WaveformCommandJson.Execute(null!, "waveform.reset", arguments.RootElement, writer));
        Assert.Throws<ArgumentNullException>(() => WaveformCommandJson.Execute(controller, "waveform.reset", arguments.RootElement, null!));
        Assert.Throws<ArgumentNullException>(() => WaveformCommandJson.WriteState(null!, ViewportOutcome.Success, writer));
        Assert.Throws<ArgumentNullException>(() => WaveformCommandJson.WriteState(controller, ViewportOutcome.Success, null!));
    }
}
