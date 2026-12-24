// .NET 10 file-based integration helper. Starts a normal visible GUI process;
// WM_CLOSE exercises the native window boundary while its render callback is active.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

if (!OperatingSystem.IsWindows()) { Console.Error.WriteLine("Windows is required."); return 1; }
if (args.Length != 2 || !File.Exists(args[0]) || !Directory.Exists(args[1]))
{ Console.Error.WriteLine("Usage: TextPerformanceWindowSmoke.cs <target-exe-or-dll> <existing-output-directory>"); return 1; }
string target = Path.GetFullPath(args[0]), output = Path.GetFullPath(args[1]);
var start = new ProcessStartInfo
{
    FileName = Path.GetExtension(target).Equals(".dll", StringComparison.OrdinalIgnoreCase) ? "dotnet" : target,
    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
    CreateNoWindow = false
};
if (start.FileName == "dotnet") start.ArgumentList.Add(target);
foreach (string value in new[] { "--output", output, "--quick", "--preview" }) start.ArgumentList.Add(value);
start.Environment["VIEWPORTFORGE_NATIVE_GPU_TESTS"] = "1";
using var process = new Process { StartInfo = start };
var firstProgress = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int progressLines = 0, firstSeriesMarkers = 0; bool finalProgress = false, sentClose = false, started = false;
Task drainOut = Task.CompletedTask, drainError = Task.CompletedTask;
var stdout = new StringBuilder(); var stderr = new StringBuilder();
// Bounded text logs preserve diagnostics without allowing an unexpected child to fill disk.
static void AppendBounded(StringBuilder log, string line)
{ const int maximum = 1_048_576; if (log.Length < maximum) log.AppendLine(line[..Math.Min(line.Length, maximum - log.Length)]); }
try
{
    if (!process.Start()) throw new InvalidOperationException("Target did not start.");
    started = true;
    drainOut = Drain(process.StandardOutput, stdout, true);
    drainError = Drain(process.StandardError, stderr, false);
    Task exited = process.WaitForExitAsync();
    Task winner = await Task.WhenAny(firstProgress.Task, exited, Task.Delay(TimeSpan.FromSeconds(60)));
    if (winner != firstProgress.Task) throw new InvalidOperationException("Target exited or timed out before its first rendered-series progress line.");
    process.Refresh();
    nint window = process.MainWindowHandle;
    if (window == 0) throw new InvalidOperationException("Rendered process has no native main window handle.");
    if (!Native.PostMessage(window, 0x0010, 0, 0)) throw new InvalidOperationException($"WM_CLOSE failed: {Marshal.GetLastWin32Error()}.");
    sentClose = true;
    await exited.WaitAsync(TimeSpan.FromSeconds(60));
    await Task.WhenAll(drainOut, drainError);
    if (process.ExitCode != 0) throw new InvalidOperationException($"Target exit code {process.ExitCode}.");
    bool resultsExist = File.Exists(Path.Combine(output, "results.json"));
    Console.WriteLine($"Window-close smoke passed: exit=0; WM_CLOSE={sentClose}; progressLines={progressLines}; firstSeriesMarkers={firstSeriesMarkers}; results.json={resultsExist}; finalProgress={finalProgress}; callbackDrainEvidence={resultsExist && finalProgress}.");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    // Only a timed-out child is terminated; ordinary failures first allow natural exit.
    if (started && !process.HasExited)
    {
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60)); }
        catch (TimeoutException) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
    }
    await Task.WhenAll(drainOut, drainError);
    return 1;
}
finally
{
    File.WriteAllText(Path.Combine(output, "window-smoke-stdout.log"), stdout.ToString());
    File.WriteAllText(Path.Combine(output, "window-smoke-stderr.log"), stderr.ToString());
}
async Task Drain(StreamReader reader, StringBuilder log, bool progress)
{
    while (await reader.ReadLineAsync() is { } line)
    {
        AppendBounded(log, line);
        if (!progress || !line.Contains(" round=", StringComparison.Ordinal) || !line.Contains(" n=", StringComparison.Ordinal)) continue;
        progressLines++;
        if (line.Contains(" static round=0 skia-cpu ", StringComparison.Ordinal)) firstSeriesMarkers++;
        if (line.Contains("320x120-32px-58 clear round=2 webgpu ", StringComparison.Ordinal)) finalProgress = true;
        firstProgress.TrySetResult();
    }
}
internal static class Native
{
    [DllImport("user32.dll", SetLastError = true, EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PostMessage(nint window, uint message, nuint wParam, nint lParam);
}
