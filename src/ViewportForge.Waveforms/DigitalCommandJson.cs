using System.Text.Json;
using ViewportForge.Interaction;

namespace ViewportForge.Waveforms;

/// <summary>Reflection-free digital timing tool metadata and structured command results using shared typed arguments.</summary>
public static class DigitalCommandJson
{
    private static readonly ViewportCommandMetadata[] metadata =
    [
        new(ViewportAction.Pan, "timing.pan", "Pan exact ticks by physical-pixel deltas"),
        new(ViewportAction.Zoom, "timing.zoom", "Zoom exact ticks at a physical-pixel anchor"),
        new(ViewportAction.Select, "timing.select", "Set measurement A at a physical pixel"),
        new(ViewportAction.Reset, "timing.reset", "Fit the inclusive source tick extent"),
        new(ViewportAction.Undo, "timing.undo", "Undo the exact tick camera or measurement"),
        new(ViewportAction.Redo, "timing.redo", "Redo the exact tick camera or measurement"),
        new(ViewportAction.Resize, "timing.resize", "Request integer physical viewport dimensions from zero through 8192"),
        new(ViewportAction.BoxZoom, "timing.boxZoom", "Fit exact ticks to a physical box"),
        new(ViewportAction.BoxSelect, "timing.boxSelect", "Select the time interval spanned by a physical box"),
        new(ViewportAction.ToggleSelect, "timing.toggleSelect", "Set measurement B at a physical pixel"),
        new(ViewportAction.MoveCursor, "timing.moveCursor", "Move the physical crosshair and inspect the held four-state value"),
        new(ViewportAction.SnapCursor, "timing.snapCursor", "Snap the crosshair horizontally to the nearest transition tick"),
        new(ViewportAction.ClearCursor, "timing.clearCursor", "Hide the timing inspection crosshair")
    ];
    /// <summary>Stable domain command names; argument contracts are shared with UI adapters.</summary>
    public static ReadOnlySpan<ViewportCommandMetadata> Commands => metadata;
    /// <summary>Writes the thirteen closed tool definitions.</summary>
    public static void ListTools(Utf8JsonWriter writer) => ViewportCommandJson.ListTools(writer, metadata);
    /// <summary>Parses and executes on the owner thread, then writes full state with explicit null unknown values.</summary>
    public static ViewportOutcome Execute(DigitalWaveformController controller, string name, JsonElement arguments, Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(controller); ArgumentNullException.ThrowIfNull(writer);
        var outcome = ViewportOutcome.InvalidInput;
        foreach (var item in metadata)
            if (item.Identifier == name)
            {
                if (ViewportCommandJson.TryParse(item.Action, arguments, out var command)) outcome = controller.Execute(command);
                break;
            }
        WriteState(controller, outcome, writer);
        return outcome;
    }
    /// <summary>Writes exact tick and delta strings, four-state binary values and explicitly named CPU preparation timing.</summary>
    public static void WriteState(DigitalWaveformController controller, ViewportOutcome outcome, Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(controller); ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject(); writer.WriteString("outcome", outcome.ToString());
        writer.WriteNumber("revision", controller.Revision); writer.WriteNumber("count", controller.Source.Count);
        writer.WriteString("viewStart", controller.ViewStart.ToString(System.Globalization.CultureInfo.InvariantCulture));
        writer.WriteString("viewSpan", controller.ViewSpan.ToString(System.Globalization.CultureInfo.InvariantCulture));
        writer.WriteString("firstTick", controller.Source.FirstTick.ToString(System.Globalization.CultureInfo.InvariantCulture));
        writer.WriteString("lastTick", controller.Source.LastTick.ToString(System.Globalization.CultureInfo.InvariantCulture));
        writer.WriteNumber("width", controller.Width); writer.WriteNumber("height", controller.Height);
        writer.WriteNumber("bitWidth", controller.Source.Width); writer.WriteNumber("preparedFrames", controller.PreparedFrames);
        WriteTick(writer,"cursorA",controller.MeasurementCursorA); WriteTick(writer,"cursorB",controller.MeasurementCursorB);
        if(controller.MeasurementDelta is {} delta)writer.WriteString("measurementDelta",delta.ToString(System.Globalization.CultureInfo.InvariantCulture));else writer.WriteNull("measurementDelta");
        writer.WriteNumber("cpuPreparationMilliseconds",controller.PreparationMilliseconds);
        writer.WriteBoolean("cursorVisible",controller.CursorVisible);
        writer.WriteStartObject("cursor");writer.WriteNumber("x",controller.CursorPosition.X);writer.WriteNumber("y",controller.CursorPosition.Y);writer.WriteEndObject();
        writer.WritePropertyName("inspection");
        if(controller.InspectCursor() is {} inspection){writer.WriteStartObject();writer.WriteString("tick",inspection.Tick.ToString(System.Globalization.CultureInfo.InvariantCulture));Span<char> value=stackalloc char[64];inspection.Value.TryFormatBinary(controller.Source.Width,value,out _);writer.WriteString("value",value[..controller.Source.Width]);writer.WriteEndObject();}else writer.WriteNullValue();
        writer.WriteEndObject();
    }
    private static void WriteTick(Utf8JsonWriter writer,string name,long? tick){if(tick is {} t)writer.WriteString(name,t.ToString(System.Globalization.CultureInfo.InvariantCulture));else writer.WriteNull(name);}
}
