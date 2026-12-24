using System.Text.Json;
using ViewportForge.Interaction;

namespace ViewportForge.Waveforms;

/// <summary>Reflection-free waveform tool metadata and structured command results using shared typed arguments.</summary>
public static class WaveformCommandJson
{
    private static readonly ViewportCommandMetadata[] metadata =
    [
        new(ViewportAction.Pan, "waveform.pan", "Pan time and voltage by physical-pixel deltas; suspend streaming follow"),
        new(ViewportAction.Zoom, "waveform.zoom", "Zoom time at a physical-pixel anchor; suspend streaming follow"),
        new(ViewportAction.Select, "waveform.select", "Place the sample inspection cursor at a physical pixel"),
        new(ViewportAction.Reset, "waveform.reset", "Fit committed time and voltage extents and resume streaming follow"),
        new(ViewportAction.Undo, "waveform.undo", "Undo the time/voltage view or selected time interval"),
        new(ViewportAction.Redo, "waveform.redo", "Redo the time/voltage view or selected time interval"),
        new(ViewportAction.Resize, "waveform.resize", "Request integer physical viewport dimensions from zero through 8192"),
        new(ViewportAction.BoxZoom, "waveform.boxZoom", "Fit time and voltage independently to a physical box"),
        new(ViewportAction.BoxSelect, "waveform.boxSelect", "Select the time interval spanned by a physical box"),
        new(ViewportAction.ToggleSelect, "waveform.toggleSelect", "Toggle the physical inspection cursor"),
        new(ViewportAction.MoveCursor, "waveform.moveCursor", "Move the physical crosshair and inspect its nearest sample"),
        new(ViewportAction.SnapCursor, "waveform.snapCursor", "Snap the crosshair horizontally to the nearest sample time"),
        new(ViewportAction.ClearCursor, "waveform.clearCursor", "Hide the sample inspection crosshair")
    ];
    /// <summary>Stable domain command names; argument contracts are shared with UI adapters.</summary>
    public static ReadOnlySpan<ViewportCommandMetadata> Commands => metadata;
    /// <summary>Writes the thirteen closed tool definitions.</summary>
    public static void ListTools(Utf8JsonWriter writer) => ViewportCommandJson.ListTools(writer, metadata);
    /// <summary>Parses and executes on the owner thread, then writes full state with explicit null unknown values.</summary>
    public static ViewportOutcome Execute(WaveformController controller, string name, JsonElement arguments, Utf8JsonWriter writer)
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
    /// <summary>Writes engineering offsets separately from the large time origin and names CPU preparation timing explicitly.</summary>
    public static void WriteState(WaveformController controller, ViewportOutcome outcome, Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(controller); ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject(); writer.WriteString("outcome", outcome.ToString());
        writer.WriteNumber("revision", controller.Revision); writer.WriteNumber("count", controller.Envelope.Source.Count);
        writer.WriteNumber("timeOrigin", controller.Envelope.Source.TimeOrigin); writer.WriteNumber("timeStartOffset", controller.TimeStart);
        writer.WriteNumber("timeSpan", controller.TimeSpan); writer.WriteNumber("voltageCenter", controller.VoltageCenter);
        writer.WriteNumber("voltageSpan", controller.VoltageSpan); writer.WriteNumber("width", controller.Width); writer.WriteNumber("height", controller.Height);
        writer.WriteBoolean("following", controller.Following); writer.WriteNumber("preparedFrames", controller.PreparedFrames);
        if (controller.SelectionStart is { } start) writer.WriteNumber("selectionStartOffset", start); else writer.WriteNull("selectionStartOffset");
        if (controller.SelectionEnd is { } end) writer.WriteNumber("selectionEndOffset", end); else writer.WriteNull("selectionEndOffset");
        writer.WriteNumber("cpuPreparationMilliseconds", controller.PreparationMilliseconds); writer.WriteBoolean("cursorVisible", controller.CursorVisible);
        writer.WriteStartObject("cursor"); writer.WriteNumber("x", controller.CursorPosition.X); writer.WriteNumber("y", controller.CursorPosition.Y); writer.WriteEndObject();
        writer.WritePropertyName("sample");
        if (controller.InspectCursor() is { } sample)
        {
            writer.WriteStartObject(); writer.WriteNumber("index", sample.Index); writer.WriteNumber("offset", sample.Offset);
            writer.WriteBoolean("known", !double.IsNaN(sample.Value));
            if (double.IsNaN(sample.Value)) writer.WriteNull("value"); else writer.WriteNumber("value", sample.Value);
            writer.WriteEndObject();
        }
        else writer.WriteNullValue();
        writer.WriteEndObject();
    }
}
