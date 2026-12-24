using System.Buffers;
using System.IO.Pipes;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ViewportForge.Automation;
using ViewportForge.Interaction;
using Xunit;
namespace ViewportForge.AutomationTests;

public sealed class CustomToolsTests
{
    private static JsonElement Definitions()
    {
        var bytes = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(bytes))
            ViewportCommandJson.ListTools(writer, [new(ViewportAction.Pan, "waveform.pan", "Pan time and voltage by physical pixels")]);
        using var doc = JsonDocument.Parse(bytes.WrittenMemory); return doc.RootElement.Clone();
    }
    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("[1]")]
    [InlineData("[{\"name\":false}]")]
    [InlineData("[{\"name\":\"x y\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{}}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"array\",\"additionalProperties\":false,\"properties\":{}}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":true,\"properties\":{}}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":[]}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{\"\":{}}}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{\"x\":0}}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{},\"required\":{}}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{},\"required\":[\"missing\"]}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{\"x\":{}},\"required\":[\"x\",\"x\"]}}]")]
    [InlineData("[{\"name\":\"x\",\"description\":3,\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{}}}]")]
    [InlineData("[{\"name\":\"x\",\"name\":\"y\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{}}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\"}}]")]
    [InlineData("[{\"name\":\"\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{}}}]")]
    [InlineData("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{}}},{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{}}}]")]
    public async Task InvalidCustomDefinitionsAreRejectedBeforeTransportReads(string json)
    {
        using var doc = JsonDocument.Parse(json); using var input = new CountingStream(); using var output = new MemoryStream();
        await Assert.ThrowsAsync<ArgumentException>(() => ViewportMcpHost.RunAsync(input, output, (_,_,_) => throw new InvalidOperationException(), doc.RootElement));
        Assert.Equal(0, input.Reads); Assert.Equal(0, output.Length);
    }
    [Fact]
    public async Task OfficialSdkDiscoversCustomToolsAndCallsTypedArguments()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        string name = "vf-custom-" + Guid.NewGuid().ToString("N");
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var clientPipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var connect = server.WaitForConnectionAsync(timeout.Token); await clientPipe.ConnectAsync(timeout.Token); await connect;
        var host = ViewportMcpHost.RunAsync(server, server, (tool,args,_) =>
        {
            bool valid = tool == "waveform.pan" && ViewportCommandJson.TryParse(ViewportAction.Pan, args, out var command) && command.Position.X == 3 && command.Position.Y == -2;
            return ValueTask.FromResult(JsonSerializer.SerializeToElement(new { outcome = valid ? "Success" : "InvalidInput" }));
        }, Definitions(), timeout.Token);
        try
        {
            await using var client = await McpClient.CreateAsync(new StreamClientTransport(clientPipe, clientPipe), cancellationToken: timeout.Token);
            var tools = await client.ListToolsAsync(cancellationToken: timeout.Token); Assert.Single(tools); Assert.Equal("waveform.pan", tools[0].Name);
            var result = await client.CallToolAsync(new CallToolRequestParams { Name = "waveform.pan", Arguments = new Dictionary<string, JsonElement> { ["x"] = JsonSerializer.SerializeToElement(3), ["y"] = JsonSerializer.SerializeToElement(-2) } }, timeout.Token);
            Assert.False(result.IsError); Assert.Equal("Success", result.StructuredContent!.Value.GetProperty("outcome").GetString());
        }
        finally { timeout.Cancel(); try { await host; } catch (OperationCanceledException) { } }
    }
    [Fact]
    public async Task DefinitionCountSizeAndDepthAreBoundedBeforeReads()
    {
        foreach (var json in new[]
        {
            "[" + string.Join(",", Enumerable.Range(0, 65).Select(i => $"{{\"name\":\"tool{i}\",\"inputSchema\":{{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{{}}}}}}")) + "]",
            "[{\"name\":\"x\",\"description\":\"" + new string('z', 32768) + "\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{}}}]",
            "[{\"name\":\"" + new string('z', 65) + "\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{}}}]",
            "[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{},\"x-metadata\":" + new string('[', 20) + "0" + new string(']', 20) + "}}]"
        })
        {
            using var doc = JsonDocument.Parse(json); using var input = new CountingStream(); using var output = new MemoryStream();
            await Assert.ThrowsAsync<ArgumentException>(() => ViewportMcpHost.RunAsync(input, output, (_,_,_) => throw new InvalidOperationException(), doc.RootElement));
            Assert.Equal(0, input.Reads);
        }
    }
    [Fact]
    public async Task AllObjectMetadataDepthIsRejectedBeforeTransportStarts()
    {
        string nested = "0";
        for (var i = 0; i < 20; i++) nested = "{\"nested\":" + nested + "}";
        using var definitions = JsonDocument.Parse("[{\"name\":\"x\",\"inputSchema\":{\"type\":\"object\",\"additionalProperties\":false,\"properties\":{},\"x-metadata\":" + nested + "}}]");
        using var input = new CountingStream(); using var output = new MemoryStream();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var run = ViewportMcpHost.RunAsync(input, output, (_,_,_) => throw new InvalidOperationException(), definitions.RootElement, stop.Token);
        try
        {
            // MemoryStream completes its first read synchronously. Admission must reject the
            // definition before constructing a transport, rather than merely failing later.
            Assert.Equal(0, input.Reads);
            await Assert.ThrowsAsync<ArgumentException>(() => run);
            Assert.Equal(0, output.Length);
        }
        finally { stop.Cancel(); try { await run; } catch { } }
    }
    [Fact]
    public void SharedParserRejectsUnregisteredActionsAndClosedArgumentViolations()
    {
        foreach (string json in new[] { "{}", "{\"x\":1}", "{\"x\":1,\"y\":2,\"extra\":3}", "{\"x\":1,\"x\":2,\"y\":3}", "{\"x\":null,\"y\":2}", "{\"x\":1e999,\"y\":2}" })
        { using var doc = JsonDocument.Parse(json); Assert.False(ViewportCommandJson.TryParse(ViewportAction.Pan, doc.RootElement, out _)); }
        using var empty = JsonDocument.Parse("{}");
        Assert.False(ViewportCommandJson.TryParse((ViewportAction)999, empty.RootElement, out _));
    }
    [Fact]
    public async Task OfficialSdkAcceptsMaximumRegistryAndPayloadAndNameBoundaries()
    {
        var commands = Enumerable.Range(0, 64).Select(i => new ViewportCommandMetadata(ViewportAction.Reset,
            i == 0 ? "x" : i == 1 ? new string('z', 64) : "tool" + i, "Boundary registration")).ToArray();
        var bytes = new ArrayBufferWriter<byte>(); using (var writer = new Utf8JsonWriter(bytes)) ViewportCommandJson.ListTools(writer, commands);
        string compact = System.Text.Encoding.UTF8.GetString(bytes.WrittenSpan);
        const string schemaMarker = "\"inputSchema\":{";
        int metadataPosition = compact.IndexOf(schemaMarker, StringComparison.Ordinal) + schemaMarker.Length;
        // Definitions have outer array/tool/schema depths 0/1/2; thirteen annotation arrays
        // put the scalar at the documented maximum recursion depth sixteen.
        compact = compact.Insert(metadataPosition, "\"x-metadata\":" + new string('[', 13) + "0" + new string(']', 13) + ",");
        // Interior whitespace counts toward admission bytes but is omitted when SDK tool DTOs are written.
        string exactLimit = compact[..^1] + new string(' ', 32768 - System.Text.Encoding.UTF8.GetByteCount(compact)) + "]";
        using var definitions = JsonDocument.Parse(exactLimit);
        Assert.Equal(32768, System.Text.Encoding.UTF8.GetByteCount(definitions.RootElement.GetRawText()));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        string name = "vf-boundary-" + Guid.NewGuid().ToString("N");
        await using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var clientPipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var connect = server.WaitForConnectionAsync(timeout.Token); await clientPipe.ConnectAsync(timeout.Token); await connect;
        Task host = ViewportMcpHost.RunAsync(server, server, (_,_,_) => ValueTask.FromResult(JsonSerializer.SerializeToElement(new { outcome = "Success" })), definitions.RootElement, timeout.Token);
        try
        {
            await using var client = await McpClient.CreateAsync(new StreamClientTransport(clientPipe, clientPipe), cancellationToken: timeout.Token);
            var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
            Assert.Equal(64, tools.Count); Assert.Contains(tools, t => t.Name == "x"); Assert.Contains(tools, t => t.Name.Length == 64);
            var result = await client.CallToolAsync(new CallToolRequestParams { Name = "x", Arguments = new Dictionary<string, JsonElement>() }, timeout.Token); Assert.False(result.IsError);
        }
        finally { timeout.Cancel(); try { await host; } catch (OperationCanceledException) { } }
    }
    private sealed class CountingStream : MemoryStream
    {
        public int Reads;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) { Reads++; return base.ReadAsync(buffer, token); }
    }
}
