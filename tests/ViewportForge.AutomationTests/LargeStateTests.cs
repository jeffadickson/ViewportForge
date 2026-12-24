using System.IO.Pipes;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ViewportForge.Automation;
using Xunit;
namespace ViewportForge.AutomationTests;
public sealed class LargeStateTests
{
    [Fact]
    public async Task Maximum_selection_state_fits_output_without_duplicating_identifiers_in_text()
    {
        using var bytes=new MemoryStream();using(var writer=new Utf8JsonWriter(bytes)){writer.WriteStartObject();writer.WriteString("outcome","Success");writer.WriteStartArray("selectedIds");for(int i=0;i<4096;i++)writer.WriteNumberValue(int.MaxValue-i);writer.WriteEndArray();writer.WriteEndObject();}
        using var document=JsonDocument.Parse(bytes.ToArray());var state=document.RootElement.Clone();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(20));string name="viewportforge-large-"+Guid.NewGuid().ToString("N");
        await using var serverPipe=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous);await using var clientPipe=new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous);
        var connect=serverPipe.WaitForConnectionAsync(stop.Token);await clientPipe.ConnectAsync(stop.Token);await connect;
        Task host=ViewportMcpHost.RunAsync(serverPipe,serverPipe,(_,_,_)=>ValueTask.FromResult(state),stop.Token);
        try {await using var client=await McpClient.CreateAsync(new StreamClientTransport(clientPipe,clientPipe),new McpClientOptions{ProtocolVersion="2026-07-28"},cancellationToken:stop.Token);var result=await client.CallToolAsync(new CallToolRequestParams{Name="viewport.boxSelect",Arguments=new Dictionary<string,JsonElement>()},stop.Token);Assert.Equal(4096,result.StructuredContent!.Value.GetProperty("selectedIds").GetArrayLength());Assert.True(Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text.Length<200);}
        finally {stop.Cancel();try{await host;}catch(OperationCanceledException){}}
    }
}
