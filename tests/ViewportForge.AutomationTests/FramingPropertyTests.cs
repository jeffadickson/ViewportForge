using System.Text;
using System.Text.Json;
using CsCheck;
using ViewportForge.Automation;
using Xunit;
namespace ViewportForge.AutomationTests;
public sealed class FramingPropertyTests
{
    [Fact]
    public Task Arbitrary_malformed_byte_suffix_is_rejected_without_publication()=>Gen.Byte.Array[0,1024].SampleAsync(async suffix=>
    {
        // Invalid first JSON token is an independent malformed-input oracle. Arbitrary
        // suffixes vary framing length and delimiter placement before early parser rejection.
        // This finite campaign does not qualify deep JSON/UTF-8 parser behavior.
        var data=new byte[suffix.Length+2];data[0]=(byte)'!';suffix.CopyTo(data,1);data[^1]=10;
        using var input=new MemoryStream(data);using var output=new MemoryStream();await using var transport=new BoundedStreamTransport(input,output,CancellationToken.None);
        await Assert.ThrowsAnyAsync<Exception>(()=>transport.Completion);Assert.False(transport.MessageReader.TryRead(out _));Assert.Equal(0,transport.PendingCount);await Assert.ThrowsAnyAsync<Exception>(()=>transport.MessageReader.Completion);
    },seed:"5646120508001",iter:1000,threads:1);
    [Fact]
    public async Task Valid_protocol_envelope_with_excessive_nested_parameters_is_rejected()
    {
        string line="{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"params\":{\"nested\":"+new string('[',17)+"0"+new string(']',17)+"}}\n";
        using var input=new MemoryStream(Encoding.UTF8.GetBytes(line));using var output=new MemoryStream();await using var transport=new BoundedStreamTransport(input,output,CancellationToken.None);
        await Assert.ThrowsAnyAsync<JsonException>(()=>transport.Completion);Assert.False(transport.MessageReader.TryRead(out _));
    }
    [Fact]
    public async Task Exact_input_limit_is_accepted_and_one_additional_byte_is_rejected()
    {
        const string prefix="{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\",\"params\":{\"padding\":\"";
        const string suffix="\"}}";
        foreach(int extra in new[]{0,1}){
            string line=prefix+new string('x',BoundedStreamTransport.InputLimit-prefix.Length-suffix.Length+extra)+suffix+"\n";
            using var input=new MemoryStream(Encoding.UTF8.GetBytes(line));using var output=new MemoryStream();await using var transport=new BoundedStreamTransport(input,output,CancellationToken.None);
            if(extra==0){await transport.Completion;Assert.True(transport.MessageReader.TryRead(out _));}else {await Assert.ThrowsAsync<InvalidDataException>(()=>transport.Completion);Assert.False(transport.MessageReader.TryRead(out _));}
        }
    }
    [Fact]
    public async Task Clean_eof_completes_reader_without_closing_caller_streams()
    {
        using var input=new MemoryStream();using var output=new MemoryStream();await using var transport=new BoundedStreamTransport(input,output,CancellationToken.None);
        await transport.Completion;await transport.MessageReader.Completion.WaitAsync(TimeSpan.FromSeconds(2));Assert.True(input.CanRead);Assert.True(output.CanWrite);
    }}
