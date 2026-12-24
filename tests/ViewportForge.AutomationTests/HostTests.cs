using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ViewportForge.Automation;
using Xunit;
namespace ViewportForge.AutomationTests;
public sealed class HostTests
{
    [Theory]
    [InlineData("2025-11-25")]
    [InlineData("2026-07-28")]
    public async Task Official_client_discovers_and_invokes_shared_tools(string version)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        string name="viewportforge-"+Guid.NewGuid().ToString("N");
        await using var serverPipe=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous);
        await using var clientPipe=new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous);
        var connect=serverPipe.WaitForConnectionAsync(timeout.Token);await clientPipe.ConnectAsync(timeout.Token);await connect;
        int calls=0;
        Task host=ViewportMcpHost.RunAsync(serverPipe,serverPipe,(tool,args,token)=>{Interlocked.Increment(ref calls);return ValueTask.FromResult(JsonSerializer.SerializeToElement(new Dictionary<string,string>{{"outcome",tool=="viewport.pan"&&args.GetProperty("x").GetInt32()==3?"Success":"InvalidInput"}}));},timeout.Token);
        try {
            await using var client=await McpClient.CreateAsync(new StreamClientTransport(clientPipe,clientPipe),new McpClientOptions{ProtocolVersion=version},cancellationToken:timeout.Token);
            var tools=await client.ListToolsAsync(cancellationToken:timeout.Token);Assert.Contains(tools,t=>t.Name=="viewport.boxZoom");Assert.Equal(13,tools.Count);
            var result=await client.CallToolAsync(new CallToolRequestParams{Name="viewport.pan",Arguments=new Dictionary<string,JsonElement>{{"x",JsonSerializer.SerializeToElement(3)},{"y",JsonSerializer.SerializeToElement(2)}}},timeout.Token);
            Assert.False(result.IsError);Assert.Equal("Success",result.StructuredContent!.Value.GetProperty("outcome").GetString());Assert.Equal(1,calls);
            var rejected=await client.CallToolAsync(new CallToolRequestParams{Name="viewport.reset",Arguments=new Dictionary<string,JsonElement>()},timeout.Token);Assert.True(rejected.IsError);Assert.Equal("InvalidInput",rejected.StructuredContent!.Value.GetProperty("outcome").GetString());
        }finally {timeout.Cancel();try{await host;}catch(OperationCanceledException){}}
        Assert.True(serverPipe.CanRead); // Host does not own caller streams.
    }
    [Theory]
    [InlineData("{")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":null,\"method\":\"tools/call\"}\n")]
    [InlineData("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"viewport.pan\",\"arguments\":{\"x\":1,\"x\":2,\"y\":3}}}\n")]
    public async Task Malformed_input_never_executes(string input)
    {
        using var stream=new MemoryStream(Encoding.UTF8.GetBytes(input));using var output=new MemoryStream();int calls=0;
        await Assert.ThrowsAnyAsync<Exception>(()=>ViewportMcpHost.RunAsync(stream,output,(_,_,_)=>{calls++;throw new InvalidOperationException();}));Assert.Equal(0,calls);Assert.True(stream.CanRead);Assert.True(output.CanWrite);
    }
    [Fact]
    public async Task Request_credits_are_held_until_response_flush()
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        string input=string.Join("",Enumerable.Range(0,33).Select(i=>$"{{\"jsonrpc\":\"2.0\",\"id\":{i},\"method\":\"ping\"}}\n"));
        using var stream=new MemoryStream(Encoding.UTF8.GetBytes(input));using var output=new MemoryStream();
        await using var transport=new BoundedStreamTransport(stream,output,timeout.Token);
        for(int i=0;i<32;i++)Assert.IsType<JsonRpcRequest>(await transport.MessageReader.ReadAsync(timeout.Token));
        Assert.Equal(32,transport.PendingCount);Assert.False(transport.Completion.IsCompleted);Assert.False(transport.MessageReader.TryRead(out _));
        await transport.SendMessageAsync(new JsonRpcResponse{Id=new RequestId(0),Result=new JsonObject()},timeout.Token);
        Assert.IsType<JsonRpcRequest>(await transport.MessageReader.ReadAsync(timeout.Token));await transport.Completion;
        Assert.Equal(32,transport.PendingCount);
    }
    [Fact]
    public async Task Duplicate_ids_and_input_bounds_close_transport()
    {
        foreach(string input in new[]{new string('x',32769)+"\n",new string('[',17)+new string(']',17)+"\n","{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n"}){
            using var stream=new MemoryStream(Encoding.UTF8.GetBytes(input));using var output=new MemoryStream();await using var transport=new BoundedStreamTransport(stream,output,CancellationToken.None);await Assert.ThrowsAnyAsync<Exception>(()=>transport.Completion);
        }
    }
    [Fact]
    public async Task Cancellation_unblocks_pending_credit_wait()
    {
        using var stop=new CancellationTokenSource();string input=string.Concat(Enumerable.Range(0,33).Select(i=>$"{{\"jsonrpc\":\"2.0\",\"id\":{i},\"method\":\"ping\"}}\n"));using var stream=new MemoryStream(Encoding.UTF8.GetBytes(input));using var output=new MemoryStream();await using var transport=new BoundedStreamTransport(stream,output,stop.Token);
        for(int i=0;i<32;i++)await transport.MessageReader.ReadAsync();stop.Cancel();await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>transport.Completion);
    }
    [Fact]
    public async Task A_blocked_flush_retains_credit_and_cancellation_releases_writer()
    {
        using var stop=new CancellationTokenSource();using var input=new MemoryStream(Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n"));using var output=new BlockedFlushStream();await using var transport=new BoundedStreamTransport(input,output,stop.Token);
        await transport.MessageReader.ReadAsync();await transport.Completion;
        var send=transport.SendMessageAsync(new JsonRpcResponse{Id=new RequestId(1),Result=new JsonObject()});await output.Flushing.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1,transport.PendingCount);Assert.False(send.IsCompleted);stop.Cancel();await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>send);Assert.Equal(1,transport.PendingCount);
    }
    [Fact]
    public async Task Oversized_response_is_rejected_before_stream_write()
    {
        using var input=new MemoryStream();using var output=new MemoryStream();await using var transport=new BoundedStreamTransport(input,output,CancellationToken.None);
        await Assert.ThrowsAnyAsync<Exception>(()=>transport.SendMessageAsync(new JsonRpcResponse{Id=new RequestId(1),Result=new JsonObject{{"value",new string('x',65536)}}}));Assert.Equal(0,output.Length);
    }
    private sealed class BlockedFlushStream:MemoryStream
    {
        internal readonly TaskCompletionSource Flushing=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async Task FlushAsync(CancellationToken cancellationToken){Flushing.TrySetResult();await Task.Delay(Timeout.InfiniteTimeSpan,cancellationToken);}
    }    [Fact]
    public async Task Disposing_pending_input_cancels_and_observes_reader_and_is_idempotent()
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));string name="viewportforge-dispose-"+Guid.NewGuid().ToString("N");
        await using var server=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous);await using var client=new NamedPipeClientStream(".",name,PipeDirection.InOut,PipeOptions.Asynchronous);var connecting=server.WaitForConnectionAsync(timeout.Token);await client.ConnectAsync(timeout.Token);await connecting;
        using var output=new MemoryStream();var transport=new BoundedStreamTransport(server,output,CancellationToken.None);Assert.False(transport.Completion.IsCompleted);
        await transport.DisposeAsync().AsTask().WaitAsync(timeout.Token);Assert.True(transport.Completion.IsCompleted);await transport.DisposeAsync();Assert.True(server.CanRead);Assert.True(output.CanWrite);
    }
    [Fact]
    public async Task Public_host_validates_required_dependencies()
    {
        using var input=new MemoryStream();using var output=new MemoryStream();
        Func<string,JsonElement,CancellationToken,ValueTask<JsonElement>> execute=(_,_,_)=>throw new InvalidOperationException();
        await Assert.ThrowsAsync<ArgumentNullException>(()=>ViewportMcpHost.RunAsync(null!,output,execute));
        await Assert.ThrowsAsync<ArgumentNullException>(()=>ViewportMcpHost.RunAsync(input,null!,execute));
        await Assert.ThrowsAsync<ArgumentNullException>(()=>ViewportMcpHost.RunAsync(input,output,null!));
    }}
