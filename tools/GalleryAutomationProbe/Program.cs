using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// A real desktop process is the automation boundary: SDK client -> bounded SDK server
// -> Avalonia owner dispatcher -> shared typed command handler. No UI state is duplicated.
if(args.Length==3&&args[0]=="--timing-close-load"){await DigitalShutdownProbe.RunAsync(args[1],args[2]);return;}
if(args.Length < 1 || args.Skip(1).Any(a => a is not ("--gpu" or "--waveform" or "--stream" or "--timing")))throw new ArgumentException("Usage: GalleryAutomationProbe gallery.dll|gallery.exe [--gpu] [--waveform] [--stream] [--timing]");
string target=Path.GetFullPath(args[0]);if(!File.Exists(target))throw new FileNotFoundException("Build the gallery first.",target);
bool timing=args.Contains("--timing"); bool gpu=args.Contains("--gpu"); bool waveform=args.Contains("--waveform");using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(40));
bool managed=Path.GetExtension(target).Equals(".dll",StringComparison.OrdinalIgnoreCase);
if(timing)await DigitalProbe.CheckStartupArgumentsAsync(target,managed,timeout.Token);
if(waveform)await WaveformProbe.CheckStartupArgumentsAsync(target,managed,timeout.Token);
var start=new ProcessStartInfo(managed?"dotnet":target){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};if(managed)start.ArgumentList.Add(target);start.ArgumentList.Add("--mcp");if(gpu)start.ArgumentList.Add("--gpu");
if(waveform){start.ArgumentList.Add("--samples");start.ArgumentList.Add("10000");if(args.Contains("--stream"))start.ArgumentList.Add("--stream");}
if(timing){start.ArgumentList.Add("--events");start.ArgumentList.Add("10000");start.ArgumentList.Add("--width");start.ArgumentList.Add("8");}
using var process=Process.Start(start)??throw new InvalidOperationException("Gallery did not start");Task<string> diagnostics=process.StandardError.ReadToEndAsync(timeout.Token);
if(timing){await DigitalProbe.RunAsync(process,diagnostics,gpu,timeout.Token);return;}
if(waveform){await WaveformProbe.RunAsync(process,diagnostics,gpu,timeout.Token);return;}
try {
    await using(var client=await McpClient.CreateAsync(new StreamClientTransport(process.StandardInput.BaseStream,process.StandardOutput.BaseStream),new McpClientOptions{ProtocolVersion="2026-07-28",DiscoverProbeTimeout=TimeSpan.FromSeconds(30),InitializationTimeout=TimeSpan.FromSeconds(35)},cancellationToken:timeout.Token)){
        var tools=await client.ListToolsAsync(cancellationToken:timeout.Token);if(tools.Count!=13 || !tools.Any(t=>t.Name=="viewport.boxZoom"))throw new InvalidOperationException("Shared tool discovery mismatch");
        async Task<JsonElement> Call(string name,Dictionary<string,JsonElement> arguments,bool error=false){var result=await client.CallToolAsync(new CallToolRequestParams{Name=name,Arguments=arguments},timeout.Token);if((result.IsError==true)!=error)throw new InvalidOperationException($"Unexpected {name} result: {result.StructuredContent}");return result.StructuredContent!.Value;}
        JsonElement Number(double value)=>JsonSerializer.SerializeToElement(value);
        var selected=await Call("viewport.select",new(){{"x",Number(52)},{"y",Number(50)}});if(selected.GetProperty("selectedId").GetInt32()!=0)throw new InvalidOperationException("Desktop selection did not reach controller: "+selected.GetRawText());
        var zoom=await Call("viewport.zoom",new(){{"x",Number(52)},{"y",Number(50)},{"factor",Number(1.25)}});if(zoom.GetProperty("camera").GetProperty("scale").GetDouble()!=2.5)throw new InvalidOperationException("Desktop zoom failed");
        ulong revision=zoom.GetProperty("revision").GetUInt64();var invalid=await Call("viewport.pan",new(){{"x",JsonSerializer.SerializeToElement("malformed")},{"y",Number(0)}},true);if(invalid.GetProperty("revision").GetUInt64()!=revision)throw new InvalidOperationException("Malformed command mutated desktop state");
        process.Refresh();NativeClient.Rectangle beforeNative=default;if(OperatingSystem.IsWindows()&&!NativeClient.GetClientRect(process.MainWindowHandle,out beforeNative))throw new InvalidOperationException("No native gallery client");
        var resized=await Call("viewport.resize",new(){{"width",Number(800)},{"height",Number(400)}});if(!resized.GetProperty("nativeResizeRequested").GetBoolean())throw new InvalidOperationException("Native resize was not requested");
        // External MCP has no layout notification. One bounded settling deadline precedes
        // the authoritative query; this checks actual host dimensions rather than echoed input.
        await Task.Delay(TimeSpan.FromMilliseconds(250),timeout.Token);
        var settled=await Call("viewport.clearCursor",new());int actualWidth=settled.GetProperty("width").GetInt32(),actualHeight=settled.GetProperty("height").GetInt32();
        if(Math.Abs(actualWidth-800)>1 || actualHeight<=0 || actualHeight==zoom.GetProperty("height").GetInt32())throw new InvalidOperationException($"Native resize did not change the real viewport: {actualWidth}x{actualHeight}");
        if(OperatingSystem.IsWindows()){process.Refresh();if(!NativeClient.GetClientRect(process.MainWindowHandle,out var native)||Math.Abs(native.Right-800)>1||native.Bottom==beforeNative.Bottom)throw new InvalidOperationException("OS client resize was not observed");Console.WriteLine($"Gallery MCP native OS client={native.Right}x{native.Bottom}");}
        Console.WriteLine($"Gallery MCP native resize settled={actualWidth}x{actualHeight}");        await Call("viewport.zoom",new(){{"x",Number(0)},{"y",Number(0)},{"factor",Number(0.1)}});
        var extreme=await Call("viewport.moveCursor",new(){{"x",Number(1e308)},{"y",Number(0)}});if(extreme.GetProperty("outcome").GetString()!="Success")throw new InvalidOperationException("Extreme cursor command failed");
        await Call("viewport.reset",new());Console.WriteLine("Gallery MCP extreme cursor readout survived and reset succeeded");
        Console.WriteLine($"Gallery MCP PASS backend={(gpu?"WebGPU":"Skia")}; tools={tools.Count}; selected=0; scale=2.5; invalid-preserved-revision={revision}; protocol=2026-07-28");
    }
    process.StandardInput.Close();await process.WaitForExitAsync(timeout.Token);string errors=await diagnostics;if(process.ExitCode!=0)throw new InvalidOperationException($"Gallery exit={process.ExitCode}; {errors}");if(Environment.GetEnvironmentVariable("VIEWPORTFORGE_TEXT_TRACE")=="1" && !gpu){if(!errors.Contains("Text trace:",StringComparison.Ordinal))throw new InvalidOperationException("Expected actual native text trace on stderr");Console.WriteLine("Gallery MCP stderr text trace observed; JSON stream remained valid");}Console.WriteLine("Gallery MCP clean EOF shutdown exit=0");
}finally{if(!process.HasExited){process.Kill(true);await process.WaitForExitAsync();}}








internal static class NativeClient
{
    [StructLayout(LayoutKind.Sequential)]internal struct Rectangle{internal int Left,Top,Right,Bottom;}
    [DllImport("user32")][return:MarshalAs(UnmanagedType.Bool)]internal static extern bool GetClientRect(nint window,out Rectangle rectangle);
}
