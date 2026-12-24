using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ViewportForge.Interaction;
namespace ViewportForge.Automation;
/// <summary>Official MCP SDK host over bounded newline-delimited streams; UI dispatch is caller-provided.</summary>
public static class ViewportMcpHost
{
    /// <summary>Runs until EOF, cancellation or a framing failure. Caller retains stream ownership.
    /// At most 32 incoming requests remain outstanding through response flush. Input/output lines
    /// are bounded to 32/64 KiB and input JSON depth to sixteen. Execute and caller streams must honor asynchronous cancellation.</summary>
    /// <remarks>A per-request cancellation notification can wait behind a full request admission window.
    /// The global cancellation token retires admission, read and write waits; arbitrary streams that ignore
    /// cancellation cannot be forcibly interrupted while preserving caller stream ownership.</remarks>
    public static async Task RunAsync(Stream input,Stream output,Func<string,JsonElement,CancellationToken,ValueTask<JsonElement>> execute,CancellationToken cancellationToken=default)
    {
        using var bytes=new MemoryStream();using(var writer=new Utf8JsonWriter(bytes))ViewportCommandJson.ListTools(writer);
        using var document=JsonDocument.Parse(bytes.ToArray());
        await RunAsync(input,output,execute,document.RootElement,cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs the bounded MCP host with one through 64 unique named tools whose object argument schemas are closed.
    /// Definitions are validated and copied before any transport reads. Caller owns streams and owner-thread dispatch.</summary>
    public static async Task RunAsync(Stream input,Stream output,Func<string,JsonElement,CancellationToken,ValueTask<JsonElement>> execute,JsonElement toolDefinitions,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(input);ArgumentNullException.ThrowIfNull(output);ArgumentNullException.ThrowIfNull(execute);
        var tools=CreateTools(toolDefinitions);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await using var transport=new BoundedStreamTransport(input,output,stop.Token);
        var options=new McpServerOptions {ServerInfo=new(){Name="ViewportForge",Version="0.3.0"},Capabilities=new(){Tools=new()},Handlers=new(){
            ListToolsHandler=(_,_)=>ValueTask.FromResult(new ListToolsResult{Tools=tools}),
            CallToolHandler=async (context,token)=>{
                var call=context.Params??throw new InvalidDataException("Missing tool arguments.");
                using var bytes=new MemoryStream(new byte[BoundedStreamTransport.InputLimit],0,BoundedStreamTransport.InputLimit,true,true);bytes.SetLength(0);
                using(var writer=new Utf8JsonWriter(bytes)){writer.WriteStartObject();if(call.Arguments!=null)foreach(var pair in call.Arguments){writer.WritePropertyName(pair.Key);pair.Value.WriteTo(writer);}writer.WriteEndObject();}
                using var document=JsonDocument.Parse(bytes.GetBuffer().AsMemory(0,(int)bytes.Length),new JsonDocumentOptions{MaxDepth=16});
                var result=await execute(call.Name,document.RootElement.Clone(),token).ConfigureAwait(false);
                bool failed=result.TryGetProperty("outcome",out var outcome)&&outcome.GetString()!="Success";
                return new CallToolResult {StructuredContent=result,Content=[new TextContentBlock{Text=failed?"Viewport command failed.":"Viewport command succeeded."}],IsError=failed};
            }}};
        await using var server=McpServer.Create(transport,options);
        Task run=server.RunAsync(stop.Token);
        try {
            var first=await Task.WhenAny(run,transport.Completion).ConfigureAwait(false);
            if(first==transport.Completion)await transport.Completion.ConfigureAwait(false);
            await run.ConfigureAwait(false);
        }finally{
            stop.Cancel();
            // Observe both losing operations; cleanup must preserve the primary failure.
            try{await run.ConfigureAwait(false);}catch{ }
            try{await transport.Completion.ConfigureAwait(false);}catch{ }
        }
    }
    private static List<Tool> CreateTools(JsonElement definitions)
    {
        if(definitions.ValueKind!=JsonValueKind.Array || definitions.GetArrayLength() is <1 or >64
            || System.Text.Encoding.UTF8.GetByteCount(definitions.GetRawText())>32768 || !UniqueProperties(definitions,0))
            throw new ArgumentException("Expected one through 64 bounded tool definitions.",nameof(definitions));
        var tools=new List<Tool>();var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in definitions.EnumerateArray())
        {
            if(item.ValueKind!=JsonValueKind.Object || !item.TryGetProperty("name",out var nameElement) || nameElement.ValueKind!=JsonValueKind.String)
                throw new ArgumentException("Each tool requires a name.",nameof(definitions));
            var name=nameElement.GetString()!;
            if(name.Length is <1 or >64 || name.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='_'&&c!='-'&&c!='.') || !names.Add(name)
                || !item.TryGetProperty("inputSchema",out var schema) || schema.ValueKind!=JsonValueKind.Object
                || !schema.TryGetProperty("type",out var type) || type.ValueKind!=JsonValueKind.String || type.GetString()!="object"
                || !schema.TryGetProperty("additionalProperties",out var extra) || extra.ValueKind!=JsonValueKind.False
                || !schema.TryGetProperty("properties",out var properties) || properties.ValueKind!=JsonValueKind.Object)
                throw new ArgumentException("Tools require unique names and closed object schemas.",nameof(definitions));
            foreach(var property in properties.EnumerateObject())
                if(property.Name.Length==0 || property.Value.ValueKind!=JsonValueKind.Object)
                    throw new ArgumentException("Schema properties must be named objects.",nameof(definitions));
            if(schema.TryGetProperty("required",out var required))
            {
                if(required.ValueKind!=JsonValueKind.Array)throw new ArgumentException("Required arguments must be an array.",nameof(definitions));
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var entry in required.EnumerateArray())
                    if(entry.ValueKind!=JsonValueKind.String || !seen.Add(entry.GetString()!) || !properties.TryGetProperty(entry.GetString()!,out _))
                        throw new ArgumentException("Required arguments must name unique schema properties.",nameof(definitions));
            }
            string? description=null;
            if(item.TryGetProperty("description",out var descriptionElement))
            {
                if(descriptionElement.ValueKind!=JsonValueKind.String)throw new ArgumentException("Description must be a string.",nameof(definitions));
                description=descriptionElement.GetString();
            }
            tools.Add(new Tool{Name=name,Description=description,InputSchema=schema.Clone()});
        }
        return tools;
    }
    private static bool UniqueProperties(JsonElement element,int depth)
    {
        if(depth>16)return false;
        if(element.ValueKind==JsonValueKind.Object)
        {
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var property in element.EnumerateObject())if(!seen.Add(property.Name)||!UniqueProperties(property.Value,depth+1))return false;
        }
        else if(element.ValueKind==JsonValueKind.Array)foreach(var child in element.EnumerateArray())if(!UniqueProperties(child,depth+1))return false;
        return true;
    }
}
