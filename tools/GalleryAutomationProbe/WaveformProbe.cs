using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// External SDK process boundary: these assertions consume the sample's actual UI-owned model.
internal static class WaveformProbe
{
    internal static async Task CheckStartupArgumentsAsync(string target, bool managed, CancellationToken token)
    {
        foreach (var arguments in new string[][] { ["--interval", "0"], ["--interval", "NaN"], ["--origin", "Infinity"], ["--samples"], ["--mcp", "--smoke"] })
        {
            var start = new ProcessStartInfo(managed ? "dotnet" : target)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            if (managed) start.ArgumentList.Add(target);
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Startup validation process failed.");
            var error = process.StandardError.ReadToEndAsync(token);
            var output = process.StandardOutput.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            if (process.ExitCode != 2 || string.IsNullOrWhiteSpace(await error) || (await output).Length != 0)
                throw new InvalidOperationException("Malformed startup options did not return the documented usage failure.");
        }
        Console.WriteLine("Waveform startup validation PASS: five malformed option cases; usage exit=2");
    }
    internal static async Task RunAsync(Process process, Task<string> diagnostics, bool gpu, CancellationToken token)
    {
        try
        {
            await using (var client = await McpClient.CreateAsync(new StreamClientTransport(process.StandardInput.BaseStream, process.StandardOutput.BaseStream),
                new McpClientOptions { ProtocolVersion = "2026-07-28", InitializationTimeout = TimeSpan.FromSeconds(35), DiscoverProbeTimeout = TimeSpan.FromSeconds(30) }, cancellationToken: token))
            {
                var tools = await client.ListToolsAsync(cancellationToken: token);
                if (tools.Count != 13 || tools.Any(t => !t.Name.StartsWith("waveform.", StringComparison.Ordinal))) throw new InvalidOperationException("Waveform domain discovery mismatch.");
                async Task<JsonElement> Call(string name, Dictionary<string, JsonElement>? arguments = null, bool error = false)
                {
                    var result = await client.CallToolAsync(new CallToolRequestParams { Name = "waveform." + name, Arguments = arguments ?? [] }, token);
                    if ((result.IsError == true) != error) throw new InvalidOperationException($"Unexpected {name}: {result.StructuredContent}");
                    return result.StructuredContent!.Value;
                }
                static JsonElement Number(double value) => JsonSerializer.SerializeToElement(value);
                static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
                var fit = await Call("reset");
                Require(fit.GetProperty("count").GetInt64() == 10000 && fit.GetProperty("preparedFrames").GetInt64() > 0, "MCP admitted before actual loaded geometry.");
                Require(fit.GetProperty("timeOrigin").GetDouble() == 1e12 && fit.GetProperty("following").GetBoolean(), "Full precision origin or follow state lost.");
                double start = fit.GetProperty("timeStartOffset").GetDouble(), span = fit.GetProperty("timeSpan").GetDouble();
                int width = fit.GetProperty("width").GetInt32(), height = fit.GetProperty("height").GetInt32();
                // Fixture index123 is explicitly unknown. Map its relative time, never origin+offset.
                var cursor = await Call("moveCursor", new() { ["x"] = Number((123e-9 - start) / span * width), ["y"] = Number(height / 2.0) });
                var sample = cursor.GetProperty("sample");
                Require(sample.GetProperty("index").GetInt64() == 123 && !sample.GetProperty("known").GetBoolean() && sample.GetProperty("value").ValueKind == JsonValueKind.Null, "Unknown cursor value was not explicit null.");
                var zoom = await Call("zoom", new() { ["x"] = Number(width / 2.0), ["y"] = Number(height / 2.0), ["factor"] = Number(2) });
                Require(zoom.GetProperty("timeSpan").GetDouble() == span / 2 && !zoom.GetProperty("following").GetBoolean(), "Time zoom/follow failed.");
                var pan = await Call("pan", new() { ["x"] = Number(20), ["y"] = Number(10) });
                Require(pan.GetProperty("timeStartOffset").GetDouble() != zoom.GetProperty("timeStartOffset").GetDouble(), "Pan did not change time.");
                var undo = await Call("undo"); Require(undo.GetProperty("timeStartOffset").GetDouble() == zoom.GetProperty("timeStartOffset").GetDouble(), "Undo failed.");
                var redo = await Call("redo"); Require(redo.GetProperty("timeStartOffset").GetDouble() == pan.GetProperty("timeStartOffset").GetDouble(), "Redo failed.");
                var selection = await Call("boxSelect", new() { ["x"] = Number(10), ["y"] = Number(10), ["endX"] = Number(100), ["endY"] = Number(100) });
                Require(selection.GetProperty("selectionStartOffset").GetDouble() < selection.GetProperty("selectionEndOffset").GetDouble(), "Selected interval not exposed.");
                ulong revision = selection.GetProperty("revision").GetUInt64();
                var invalid = await Call("pan", new() { ["x"] = JsonSerializer.SerializeToElement("bad"), ["y"] = Number(0) }, true);
                Require(invalid.GetProperty("revision").GetUInt64() == revision && invalid.GetProperty("selectionStartOffset").GetDouble() == selection.GetProperty("selectionStartOffset").GetDouble(), "Malformed command mutated state.");
                var resized = await Call("resize", new() { ["width"] = Number(800), ["height"] = Number(400) });
                Require(resized.GetProperty("nativeResizeRequested").GetBoolean(), "Native resize missing.");
                // The process API has no external layout event. A bounded settling delay precedes
                // the authoritative state check; model/publication acquisition itself never polls.
                await Task.Delay(250, token);
                var settled = await Call("clearCursor");
                Require(Math.Abs(settled.GetProperty("width").GetInt32() - 800) <= 1 && settled.GetProperty("height").GetInt32() > 0, "Actual native resize failed.");
                var reset = await Call("reset"); Require(reset.GetProperty("following").GetBoolean() && reset.GetProperty("timeStartOffset").GetDouble() == start && reset.GetProperty("selectionStartOffset").ValueKind == JsonValueKind.Null, "Reset did not fit/follow/clear selection.");
                Console.WriteLine($"Waveform MCP PASS backend={(gpu ? "WebGPU" : "Skia")}; tools={tools.Count}; samples=10000; unknown-index=123; value=null; selection-exposed=true; invalid-preserved-revision={revision}; protocol=2026-07-28");
            }
            process.StandardInput.Close(); await process.WaitForExitAsync(token);
            string errors = await diagnostics;
            if (process.ExitCode != 0) throw new InvalidOperationException($"Waveform exit={process.ExitCode}; {errors}");
            Console.WriteLine("Waveform MCP clean EOF shutdown exit=0");
        }
        finally { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } }
    }
}
