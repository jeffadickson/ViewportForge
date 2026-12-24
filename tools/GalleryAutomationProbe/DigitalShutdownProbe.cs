using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

/// <summary>Windows close-during-mapped-validation regression at the actual native window boundary.</summary>
internal static class DigitalShutdownProbe
{
    internal static async Task RunAsync(string targetPath, string mappedPath)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Native close probe requires Windows.");
        string target = Path.GetFullPath(targetPath), mapped = Path.GetFullPath(mappedPath);
        if (!File.Exists(target) || !File.Exists(mapped)) throw new FileNotFoundException("Viewer and canonical mapped fixture must exist.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var start = new ProcessStartInfo(Path.GetExtension(target).Equals(".dll", StringComparison.OrdinalIgnoreCase) ? "dotnet" : target)
        { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (Path.GetExtension(target).Equals(".dll", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(target);
        foreach (string argument in new[] { "--mapped", mapped, "--width", "8", "--mcp" }) start.ArgumentList.Add(argument);
        start.Environment["VIEWPORTFORGE_SHUTDOWN_TRACE"] = "1";
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Viewer startup failed.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(deadline.Token); var trace = new StringBuilder();
            // The worker signals before canonical validation/index construction. This avoids
            // fixed-delay guessing and deliberately closes before loaded MCP admission.
            while (true)
            {
                string? line = await process.StandardError.ReadLineAsync(deadline.Token);
                if (line is null) throw new InvalidOperationException("Viewer exited before mapped worker startup: " + trace);
                trace.AppendLine(line); if (line == "Digital mapped load started") break;
            }
            // Worker startup is launched from Window.Opened; its native window already exists.
            process.Refresh(); nint window = process.MainWindowHandle;
            if (window == 0 || !PostMessage(window, 0x0010, 0, 0)) throw new InvalidOperationException("Native WM_CLOSE could not be delivered.");
            var remainder = process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token); trace.Append(await remainder);
            if (process.ExitCode != 0 || !trace.ToString().Contains("Digital shutdown drained", StringComparison.Ordinal) || trace.ToString().Contains("Digital MCP admitted", StringComparison.Ordinal) || (await output).Length != 0)
                throw new InvalidOperationException($"Close/drain failed: exit={process.ExitCode}; trace={trace}");
            Console.WriteLine($"Digital mapped close PASS: native WM_CLOSE; worker-start observed; all workers drained; MCP not admitted; exit={process.ExitCode}; fixture-bytes={new FileInfo(mapped).Length}");
            Console.Write(trace);
        }
        finally { if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); } }
    }
    [DllImport("user32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nuint wParam, nint lParam);
}
