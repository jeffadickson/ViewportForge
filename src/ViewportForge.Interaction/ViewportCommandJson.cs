using System.Text.Json;
using ViewportForge.Core;
namespace ViewportForge.Interaction;

/// <summary>Reflection-free JSON tool discovery and validated dispatch through the typed controller.</summary>
public static class ViewportCommandJson
{
    private static string[] Parameters(ViewportAction action) => action switch
    {
        ViewportAction.Resize => Size,
        ViewportAction.Zoom => Zoom,
        ViewportAction.BoxZoom or ViewportAction.BoxSelect => Box,
        ViewportAction.Pan or ViewportAction.Select or ViewportAction.ToggleSelect or ViewportAction.MoveCursor or ViewportAction.SnapCursor => Point,
        _ => Empty
    };
    private static readonly string[] Point = ["x", "y"], Size = ["width", "height"], Zoom = ["x", "y", "factor"], Box = ["x", "y", "endX", "endY"], Empty = [];

    /// <summary>Writes an array of stable tool definitions with closed, required named numeric arguments.</summary>
    public static void ListTools(Utf8JsonWriter writer)
        => ListTools(writer, ViewportController.Commands);

    /// <summary>Writes caller-supplied domain command names using the shared closed numeric argument schemas.</summary>
    public static void ListTools(Utf8JsonWriter writer, ReadOnlySpan<ViewportCommandMetadata> commands)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartArray();
        foreach (var command in commands)
        {
            writer.WriteStartObject(); writer.WriteString("name", command.Identifier); writer.WriteString("description", command.Description);
            writer.WriteStartObject("inputSchema"); writer.WriteString("type", "object"); writer.WriteBoolean("additionalProperties", false);
            writer.WriteStartObject("properties");
            foreach (var name in Parameters(command.Action)) { writer.WriteStartObject(name); writer.WriteString("type", command.Action == ViewportAction.Resize ? "integer" : "number"); writer.WriteEndObject(); }
            writer.WriteEndObject(); writer.WriteStartArray("required");
            foreach (var name in Parameters(command.Action)) writer.WriteStringValue(name);
            writer.WriteEndArray(); writer.WriteEndObject(); writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    /// <summary>Validates all arguments before executing; writes a typed outcome and current state. Caller marshals to the controller owner.</summary>
    public static ViewportOutcome Execute(ViewportController controller, string toolName, JsonElement arguments, Utf8JsonWriter result)
    {
        ArgumentNullException.ThrowIfNull(controller); ArgumentNullException.ThrowIfNull(result);
        var outcome = ViewportOutcome.InvalidInput;
        foreach (var metadata in ViewportController.Commands)
        {
            if (metadata.Identifier != toolName) continue;
            if (TryParse(metadata.Action, arguments, out var command)) outcome = controller.Execute(command);
            break;
        }
        result.WriteStartObject(); result.WriteString("outcome", outcome.ToString()); result.WriteNumber("revision", controller.Revision);
        result.WriteStartObject("camera"); result.WriteNumber("x", controller.Camera.Origin.X); result.WriteNumber("y", controller.Camera.Origin.Y); result.WriteNumber("scale", controller.Camera.Scale); result.WriteEndObject();
        result.WriteNumber("width", controller.Width); result.WriteNumber("height", controller.Height); result.WriteNumber("selectedId", controller.SelectedId); result.WriteNumber("selectedCount", controller.SelectedCount);
        result.WriteStartArray("selectedIds"); Span<int> ids = stackalloc int[4096]; controller.TryCopySelectedIds(ids, out var count); for (var i = 0; i < count; i++) result.WriteNumberValue(ids[i]); result.WriteEndArray();
        result.WriteBoolean("cursorVisible", controller.CursorVisible); result.WriteStartObject("cursor"); result.WriteNumber("x", controller.CursorPosition.X); result.WriteNumber("y", controller.CursorPosition.Y); result.WriteEndObject(); result.WriteEndObject();
        return outcome;
    }

    /// <summary>Parses the complete closed numeric schema for an action without executing it; rejects missing, duplicate, extra and nonfinite inputs.</summary>
    public static bool TryParse(ViewportAction action, JsonElement arguments, out ViewportCommand command)
    {
        command = default;
        if (!Enum.IsDefined(action)) return false;
        if (arguments.ValueKind != JsonValueKind.Object) return false;
        var names = Parameters(action); Span<double> values = stackalloc double[4]; var seen = 0;
        foreach (var property in arguments.EnumerateObject())
        {
            var index = -1;
            for (int i = 0; i < names.Length; i++) if (property.NameEquals(names[i])) { index = i; break; }
            if (index < 0 || (seen & (1 << index)) != 0 || property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetDouble(out var value) || !double.IsFinite(value)) return false;
            seen |= 1 << index; values[index] = value;
        }
        if (seen != (1 << names.Length) - 1) return false;
        command = new(action, names.Length >= 2 ? new(values[0], values[1]) : default, action == ViewportAction.Zoom ? values[2] : 0,
            action is ViewportAction.BoxZoom or ViewportAction.BoxSelect ? new WorldPoint(values[2], values[3]) : null);
        return true;
    }
}
