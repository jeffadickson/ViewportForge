using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Channels;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
[assembly: InternalsVisibleTo("ViewportForge.AutomationTests")]
namespace ViewportForge.Automation;

// Only framing/backpressure are custom: the official SDK owns JSON-RPC contracts,
// MCP version negotiation, dispatch, cancellation and lifecycle. SDK stream transport
// uses an unbounded receive channel; this adapter bounds work through response flush.
internal sealed class BoundedStreamTransport : ITransport
{
    internal const int RequestCapacity=32, InputLimit=32768, OutputLimit=65536;
    private static readonly JsonTypeInfo<JsonRpcMessage> MessageType=(JsonTypeInfo<JsonRpcMessage>)McpJsonUtilities.DefaultOptions.GetTypeInfo(typeof(JsonRpcMessage));
    private readonly Stream input,output;
    private readonly CancellationTokenSource stop;
    private readonly Channel<JsonRpcMessage> messages=Channel.CreateBounded<JsonRpcMessage>(new BoundedChannelOptions(RequestCapacity){FullMode=BoundedChannelFullMode.Wait,SingleReader=true,SingleWriter=true});
    private readonly SemaphoreSlim requests=new(RequestCapacity),writeGate=new(1);
    private readonly HashSet<RequestId> pending=[];
    private readonly object sync=new();
    private bool disposed;
    internal BoundedStreamTransport(Stream input,Stream output,CancellationToken cancellationToken){this.input=input;this.output=output;stop=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);Completion=PumpAsync();}
    public string? SessionId=>null;
    public ChannelReader<JsonRpcMessage> MessageReader=>messages.Reader;
    internal Task Completion {get;}
    internal int PendingCount {get {lock(sync)return pending.Count;}}
    private async Task PumpAsync()
    {
        var read=new byte[4096];var line=new byte[InputLimit];int length=0;
        try {
            while(true){int count=await input.ReadAsync(read,stop.Token).ConfigureAwait(false);if(count==0){if(length!=0)throw new InvalidDataException("MCP input ended inside a line.");break;}
                for(int i=0;i<count;i++){byte b=read[i];if(b!=10){if(length==InputLimit)throw new InvalidDataException("MCP input line exceeds 32768 bytes.");line[length++]=b;continue;}
                    if(length==0)continue;
                    var message=Parse(line.AsMemory(0,length));length=0;
                    if(message is JsonRpcRequest request){await requests.WaitAsync(stop.Token).ConfigureAwait(false);lock(sync){if(!pending.Add(request.Id)){requests.Release();throw new InvalidDataException("Duplicate outstanding MCP request ID.");}}}
                    await messages.Writer.WriteAsync(message,stop.Token).ConfigureAwait(false);
                }
            }
            messages.Writer.TryComplete();
        }catch(Exception error){messages.Writer.TryComplete(error);stop.Cancel();throw;}
    }
    private static JsonRpcMessage Parse(ReadOnlyMemory<byte> line)
    {
        // Validate depth before SDK's polymorphic JSON-RPC conversion allocates protocol objects.
        using var document=JsonDocument.Parse(line,new JsonDocumentOptions{MaxDepth=16});
        RejectDuplicateProperties(document.RootElement);
        return JsonSerializer.Deserialize(line.Span,MessageType)??throw new InvalidDataException("Null MCP message.");
    }
    private static void RejectDuplicateProperties(JsonElement element)
    {
        // Dictionary conversion would otherwise erase duplicate tool arguments before domain validation.
        if(element.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var property in element.EnumerateObject()){if(!names.Add(property.Name))throw new JsonException("Duplicate JSON property.");RejectDuplicateProperties(property.Value);}}
        else if(element.ValueKind==JsonValueKind.Array)foreach(var item in element.EnumerateArray())RejectDuplicateProperties(item);
    }
    public async Task SendMessageAsync(JsonRpcMessage message,CancellationToken cancellationToken=default)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(stop.Token,cancellationToken);
        await writeGate.WaitAsync(linked.Token).ConfigureAwait(false);
        try {
            // A nonexpanding stream enforces the output bound during serialization, before writes.
            var bytes=new byte[OutputLimit];using var encoded=new MemoryStream(bytes,0,bytes.Length,true,true);encoded.SetLength(0);
            JsonSerializer.Serialize(encoded,message,MessageType);
            int length=checked((int)encoded.Length);if(length>=OutputLimit)throw new InvalidDataException("MCP output exceeds 65536 bytes including newline.");
            bytes[length++]=10;await output.WriteAsync(bytes.AsMemory(0,length),linked.Token).ConfigureAwait(false);await output.FlushAsync(linked.Token).ConfigureAwait(false);
            RequestId? id=message switch {JsonRpcResponse response=>response.Id,JsonRpcError error=>error.Id,_=>null};
            if(id is {} completed){lock(sync){if(pending.Remove(completed))requests.Release();}}
        }catch{stop.Cancel();throw;}finally{writeGate.Release();}
    }
    public async ValueTask DisposeAsync()
    {
        if(disposed)return;disposed=true;stop.Cancel();
        try{await Completion.ConfigureAwait(false);}catch(OperationCanceledException)when(stop.IsCancellationRequested){}catch{ /* RunAsync observes and propagates framing failures. */ }
        // Caller owns streams. Do not dispose semaphores while SDK send continuations may unwind.
        messages.Writer.TryComplete();stop.Dispose();
    }
}
