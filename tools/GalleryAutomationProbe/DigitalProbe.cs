using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// Exercises the actual desktop owner through the official SDK rather than duplicating a controller.
internal static class DigitalProbe
{
    internal static async Task CheckStartupArgumentsAsync(string target, bool managed, CancellationToken token)
    {
        foreach (string[] arguments in new string[][] { ["--width", "0"], ["--width", "65"], ["--events", "127"], ["--events"], ["--mcp", "--smoke"] })
        {
            var start = new ProcessStartInfo(managed ? "dotnet" : target) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            if (managed) start.ArgumentList.Add(target);
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Startup process failed.");
            var output = process.StandardOutput.ReadToEndAsync(token); var error = process.StandardError.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            Require(process.ExitCode == 2 && (await output).Length == 0 && !string.IsNullOrWhiteSpace(await error), "Invalid startup must fail before GUI creation with exit 2.");
        }
        Console.WriteLine("Digital startup PASS: five negative options; exit=2");
    }
    internal static async Task RunAsync(Process process, Task<string> diagnostics, bool gpu, CancellationToken token)
    {
        try
        {
            await using (var client = await McpClient.CreateAsync(new StreamClientTransport(process.StandardInput.BaseStream, process.StandardOutput.BaseStream), new McpClientOptions { ProtocolVersion = "2026-07-28", InitializationTimeout = TimeSpan.FromSeconds(35), DiscoverProbeTimeout = TimeSpan.FromSeconds(30) }, cancellationToken: token))
            {
                var tools = await client.ListToolsAsync(cancellationToken: token);
                Require(tools.Count == 13 && tools.All(t => t.Name.StartsWith("timing.", StringComparison.Ordinal)), "Digital tool discovery mismatch.");
                async Task<JsonElement> Call(string name, Dictionary<string, JsonElement>? arguments = null, bool error = false)
                {
                    var result = await client.CallToolAsync(new CallToolRequestParams { Name = "timing." + name, Arguments = arguments ?? [] }, token);
                    Require((result.IsError == true) == error, $"Unexpected {name}: {result.StructuredContent}"); return result.StructuredContent!.Value;
                }
                static JsonElement N(double value) => JsonSerializer.SerializeToElement(value);
                static Int128 Tick(JsonElement state, string name) { var value = state.GetProperty(name); Require(value.ValueKind == JsonValueKind.String, name + " must be an exact JSON string."); return Int128.Parse(value.GetString()!, CultureInfo.InvariantCulture); }
                var fit = await Call("reset"); long first = long.MinValue + 1000000;
                Require(Tick(fit, "firstTick") == first && Tick(fit, "lastTick") == (Int128)first + 99999 && Tick(fit, "viewStart") == first && Tick(fit, "viewSpan") == 100000, "Exact near-MinValue fixture extent lost.");
                Require(fit.GetProperty("count").GetInt64() == 10000 && fit.GetProperty("bitWidth").GetInt32() == 8 && fit.GetProperty("preparedFrames").GetInt64() > 0, "MCP admitted before loaded geometry.");
                int width = fit.GetProperty("width").GetInt32(), height = fit.GetProperty("height").GetInt32();
                // Held fixture intervals 0 and 37 are respectively all X and all Z.
                var x = await Call("moveCursor", new() { ["x"] = N(0), ["y"] = N(height / 2.0) });
                Require(x.GetProperty("inspection").GetProperty("value").GetString() == "XXXXXXXX", "Unknown bus was replaced with binary zero.");
                var z = await Call("moveCursor", new() { ["x"] = N(375.0 / 100000 * width), ["y"] = N(height / 2.0) });
                Require(z.GetProperty("inspection").GetProperty("value").GetString() == "ZZZZZZZZ", "High impedance bus lost.");
                await Call("select", new() { ["x"] = N(width / 4.0), ["y"] = N(1) });
                var selected = await Call("toggleSelect", new() { ["x"] = N(width * .75), ["y"] = N(1) });
                Require(Tick(selected, "measurementDelta") == Tick(selected, "cursorB") - Tick(selected, "cursorA"), "Exact signed A/B measurement failed.");
                ulong revision = selected.GetProperty("revision").GetUInt64();
                var invalid = await Call("pan", new() { ["x"] = JsonSerializer.SerializeToElement("bad"), ["y"] = N(0) }, true);
                Require(invalid.GetProperty("revision").GetUInt64() == revision && Tick(invalid, "cursorA") == Tick(selected, "cursorA"), "Malformed input changed state.");
                var zoom = await Call("zoom", new() { ["x"] = N(width / 2.0), ["y"] = N(1), ["factor"] = N(2) });
                Require(Tick(zoom, "viewSpan") == 50000, "Integer zoom span failed.");
                var pan = await Call("pan", new() { ["x"] = N(10), ["y"] = N(0) });
                Require(Tick(pan, "viewStart") != Tick(zoom, "viewStart"), "Pan failed.");
                var undo = await Call("undo"); Require(Tick(undo, "viewStart") == Tick(zoom, "viewStart"), "Undo failed.");
                var redo = await Call("redo"); Require(Tick(redo, "viewStart") == Tick(pan, "viewStart"), "Redo failed.");
                var box = new Dictionary<string, JsonElement> { ["x"] = N(width / 4.0), ["y"] = N(1), ["endX"] = N(width * .75), ["endY"] = N(height - 1) };
                await Call("boxSelect", box); var boxZoom = await Call("boxZoom", box);
                Require(Tick(boxZoom, "viewSpan") < Tick(zoom, "viewSpan"), "Box zoom failed.");
                await Call("reset");
                var resized = await Call("resize", new() { ["width"] = N(800), ["height"] = N(400) });
                Require(resized.GetProperty("outcome").GetString() == "Success", "Resize command rejected.");
                // External process transport has no layout notification. One bounded settling
                // deadline is followed by an authoritative state query, as in the legacy probe.
                await Task.Delay(250, token);
                var settled = await Call("clearCursor"); int actualWidth = settled.GetProperty("width").GetInt32(), actualHeight = settled.GetProperty("height").GetInt32();
                Require(Math.Abs(actualWidth - 800) <= 1 && Math.Abs(actualHeight - 400) <= 1 && (width != actualWidth || height != actualHeight), $"Actual native resize failed: initial={width}x{height}, actual={actualWidth}x{actualHeight}; state={settled.GetRawText()}");
                var end = await Call("snapCursor", new() { ["x"] = N(Math.BitDecrement((double)actualWidth)), ["y"] = N(1) });
                Require(Tick(end.GetProperty("inspection"), "tick") == (Int128)first + 99990, "Final transition snap failed.");
                Console.WriteLine($"Digital MCP PASS backend={(gpu ? "WebGPU" : "Skia")}; tools={tools.Count}; exact-first={first}; A/B Int128 delta; X/Z; invalid-revision={revision}; actual-resize={actualWidth}x{actualHeight}; final-transition={first + 99990}");
            }
            process.StandardInput.Close(); await process.WaitForExitAsync(token);
            string errors = await diagnostics; Require(process.ExitCode == 0, $"Digital exit={process.ExitCode}; {errors}");
            Console.WriteLine("Digital MCP clean EOF shutdown exit=0");
        }
        finally { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } }
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
