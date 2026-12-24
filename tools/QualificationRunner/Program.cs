using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

// Orchestration only: all application behavior stays in the actual experiment entry point.
// ArgumentList preserves literal argument boundaries; no command is evaluated by a shell.
var root = Directory.GetCurrentDirectory();
if (!Directory.Exists(Path.Combine(root, "experiments", "SurfaceProbe"))) throw new DirectoryNotFoundException("Run from the repository root");
var m3 = args.Contains("--m3");
var m4 = args.Contains("--m4");
if (m4 && (m3 || args.Contains("--decision"))) throw new ArgumentException("Select one milestone workflow.");
var softwareGpu = args.Contains("--software-gpu");
if (softwareGpu && !m3 && !m4) throw new ArgumentException("--software-gpu requires --m3 or --m4.");
if (m3 && args.Contains("--decision")) throw new ArgumentException("--m3 and --decision select separate qualification workflows.");
var nativeGpuRequested = args.Contains("--gpu") || softwareGpu;
var physicalGpuRequested = args.Contains("--gpu") && !softwareGpu;
var artifactRoot = Environment.GetEnvironmentVariable("CODEX_ARTIFACT_ROOT") ?? (OperatingSystem.IsWindows() ? @"E:\Artifacts" : Path.Combine(Path.GetTempPath(), "ViewportForgeArtifacts"));
var parent = Path.GetDirectoryName(Path.GetFullPath(artifactRoot))!;
if (!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
Directory.CreateDirectory(artifactRoot);
var output = Path.Combine(artifactRoot, "ViewportForge", System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, "qualification-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));
Directory.CreateDirectory(output);
Console.WriteLine("Artifacts: " + output);
var build = Path.Combine(output, "build");
var steps = new List<Step>{
 new("build",["build","ViewportForge.slnx","-c","Release","--artifacts-path",build,"-p:RestoreLockedMode=true"])
};
if (m3 || m4)
{
    // Qualify the shipped public entry points; the historical M1 experiment workflow remains below.
    steps.Add(new("m3-full-coverage", ["test", "ViewportForge.slnx", "-c", "Release", "--no-build", "--artifacts-path", build,
        "--collect:XPlat Code Coverage", "--logger", "trx", "--results-directory", Path.Combine(output, "coverage")]));
    var benchmarks = Path.Combine(build, "bin", "ViewportForge.Benchmarks", "release", "ViewportForge.Benchmarks.dll");
    steps.Add(new("m3-cpu-interaction", [benchmarks, "--interaction-probe"]));
    if (args.Contains("--desktop"))
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Desktop qualification supports Windows and Linux X11.");
        var gallery = Path.Combine(build, "bin", "InteractiveGallery", "release", "InteractiveGallery.dll");
        var automation = Path.Combine(build, "bin", "GalleryAutomationProbe", "release", "GalleryAutomationProbe.dll");
        steps.Add(new("m3-skia-desktop", [gallery, "--smoke"]));
        steps.Add(new("m3-skia-mcp-process", [automation, gallery]));
        if (physicalGpuRequested && OperatingSystem.IsWindows())
        {
            steps.Add(new("m3-gpu-desktop", [gallery, "--gpu", "--smoke"]));
            steps.Add(new("m3-gpu-mcp-process", [automation, gallery, "--gpu"]));
        }
    }
    // The timing probe deliberately requires hardware. Software Vulkan is differential execution,
    // not physical-device or Windows HWND qualification, even when --gpu was also supplied.
    if (physicalGpuRequested) steps.Add(new("m3-gpu-text-timing", [benchmarks, "--gpu-text-probe"]));
    if (m4)
    {
        var dataOutput = Path.Combine(output, "analog-data"); Directory.CreateDirectory(dataOutput);
        var dataProbe = Path.Combine(build, "bin", "AnalogDataProbe", "release", "AnalogDataProbe.dll");
        steps.Add(new("m4-mapped-data-oracle", [dataProbe, dataOutput, args.Contains("--large") ? "100000000" : "1000000", "240"]));
        if (physicalGpuRequested) steps.Add(new("m4-waveform-frame-timing", [benchmarks, "--analog-viewport-probe", Path.Combine(dataOutput, args.Contains("--large") ? "analog-v1-100000000.f64" : "analog-v1-1000000.f64")]));
        if (args.Contains("--desktop"))
        {
            var waveform = Path.Combine(build, "bin", "WaveformViewer", "release", "WaveformViewer.dll");
            var automation = Path.Combine(build, "bin", "GalleryAutomationProbe", "release", "GalleryAutomationProbe.dll");
            steps.Add(new("m4-skia-viewer", [waveform, "--smoke"]));
            steps.Add(new("m4-skia-stream", [waveform, "--stream", "--smoke"]));
            steps.Add(new("m4-skia-mcp-process", [automation, waveform, "--waveform"]));
            if (physicalGpuRequested && OperatingSystem.IsWindows())
            {
                steps.Add(new("m4-gpu-viewer", [waveform, "--gpu", "--smoke"]));
                steps.Add(new("m4-gpu-stream", [waveform, "--gpu", "--stream", "--smoke"]));
                steps.Add(new("m4-gpu-mcp-process", [automation, waveform, "--waveform", "--gpu"]));
                steps.Add(new("m4-gpu-mapped-viewer", [waveform, "--gpu", "--mapped", Path.Combine(dataOutput, args.Contains("--large") ? "analog-v1-100000000.f64" : "analog-v1-1000000.f64"), "--interval", "0.000001", "--origin", "1000000000000", "--smoke"]));
            }
        }
    }
}
else
{
    steps.Add(new("unit-coverage",["test","tests/ViewportForge.ExperimentTests","-c","Release","--no-build","--artifacts-path",build,"--collect:XPlat Code Coverage","--results-directory",Path.Combine(output,"coverage")]));
    steps.Add(new("engineering-coverage", ["test", "tests/ViewportForge.EngineeringTests", "-c", "Release", "--no-build", "--artifacts-path", build, "--collect:XPlat Code Coverage", "--results-directory", Path.Combine(output, "engineering-coverage")]));
    var probe = Path.Combine(build, "bin", "SurfaceProbe", "release", "SurfaceProbe.dll");
    steps.Add(new("negative-mode", [probe, "invalid-mode"], 1));
    steps.Add(new("negative-text", [probe, "skia", "not-an-integer"], 1));
    steps.Add(new("negative-overflow", [probe, "skia", "9999999999999999999999999"], 1));
    steps.Add(new("negative-bound", [probe, "skia", "0"], 1));
    steps.Add(new("skia-720p", [probe, "skia", "1280", "720", "16384", "120"]));
    steps.Add(new("skia-4k", [probe, "skia", "3840", "2160", "16384", "120"]));
    if (args.Contains("--gpu"))
    {
        steps.Add(new("raw-reference", [probe, "raw-check"]));
        steps.Add(new("raw-lifecycle", [probe, "raw-lifecycle", "1024", "512", "129", "8"]));
        steps.Add(new("raw-720p", [probe, "raw-gpu", "1280", "720", "16384", "240"]));
        steps.Add(new("raw-4k", [probe, "raw-gpu", "3840", "2160", "16384", "240"]));
        steps.Add(new("uploaded-reference", [probe, "raw-check", "1024", "512", "16384", "120", "--uploaded"]));
        steps.Add(new("uploaded-720p", [probe, "raw-gpu", "1280", "720", "16384", "240", "--uploaded"]));
        steps.Add(new("uploaded-4k", [probe, "raw-gpu", "3840", "2160", "16384", "240", "--uploaded"]));
        steps.Add(new("gpu-reference", [probe, "gpu-check"]));
        steps.Add(new("gpu-720p", [probe, "gpu", "1280", "720", "16384", "120"]));
        steps.Add(new("gpu-4k", [probe, "gpu", "3840", "2160", "16384", "120"]));
    }
    if (args.Contains("--desktop"))
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Desktop trial supports Windows and Linux X11");
        steps.Add(new("standalone", [probe, "native", "1280", "720", "16384", "3", "--smoke"]));
        steps.Add(new("avalonia-skia", [probe, "avalonia-skia", "1280", "720", "16384", "120", "--smoke"]));
        steps.Add(new("avalonia-gpu", [probe, "avalonia-gpu", "1280", "720", "16384", "120", "--smoke"]));
        steps.Add(new("standalone-uploaded", [probe, "native", "1280", "720", "16384", "3", "--smoke", "--uploaded"]));
        steps.Add(new("avalonia-skia-uploaded", [probe, "avalonia-skia", "1280", "720", "16384", "120", "--smoke", "--uploaded"]));
        steps.Add(new("avalonia-gpu-uploaded", [probe, "avalonia-gpu", "1280", "720", "16384", "120", "--smoke", "--uploaded"]));
    }
    if (args.Contains("--decision"))
    {
        if (!args.Contains("--desktop")) throw new ArgumentException("--decision requires --desktop");
        steps.Add(new("waveform-skia", [probe, "waveform-skia", "1280", "720", "1000000", "--smoke"]));
        steps.Add(new("waveform-gpu", [probe, "waveform-gpu", "1280", "720", "1000000", "--smoke"]));
        if (OperatingSystem.IsWindows())
        {
            var composition = Path.Combine(build, "bin", "CompositionProbe", "release", "CompositionProbe.dll");
            steps.Add(new("composition-d3d11", [composition, "--smoke"]));
            steps.Add(new("composition-webgpu", [composition, "--webgpu", "--smoke"]));
        }
}
}
var before = CaptureHashes(root);
var results = new List<object>(); var failures = 0;
foreach (var step in steps)
{
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    // Explicit opt-ins prevent an inherited shell flag from silently changing CPU CI scope.
    start.Environment["VIEWPORTFORGE_NATIVE_GPU_TESTS"] = nativeGpuRequested ? "1" : "0";
    start.Environment["VIEWPORTFORGE_ALLOW_SOFTWARE_GPU"] = softwareGpu ? "1" : "0";
    start.Environment["VIEWPORTFORGE_DESKTOP_TESTS"] = args.Contains("--desktop") ? "1" : "0";
    foreach (var arg in step.Arguments) start.ArgumentList.Add(arg);
    var timer = Stopwatch.StartNew(); using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start dotnet");
    var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
    var timedOut = false;
    try { await process.WaitForExitAsync(deadline.Token); }
    catch (OperationCanceledException) { timedOut = true; process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
    var text = await stdout + Environment.NewLine + await stderr;
    await File.WriteAllTextAsync(Path.Combine(output, step.Name + ".log"), text);
    var passed = !timedOut && process.ExitCode == step.ExpectedExit;
    if (!passed) failures++;
    results.Add(new { step.Name, step.Arguments, step.ExpectedExit, ActualExit = process.ExitCode, Passed = passed, TimedOut = timedOut, ElapsedMs = timer.Elapsed.TotalMilliseconds,
        NativeGpuTests = start.Environment["VIEWPORTFORGE_NATIVE_GPU_TESTS"], AllowSoftwareGpu = start.Environment["VIEWPORTFORGE_ALLOW_SOFTWARE_GPU"], DesktopTests = start.Environment["VIEWPORTFORGE_DESKTOP_TESTS"] });
    Console.WriteLine($"{step.Name}: {(passed ? "PASS" : "FAIL")} exit={process.ExitCode}");
}
var after = CaptureHashes(root);
var unchanged = before.SequenceEqual(after);
if (!unchanged) { failures++; Console.Error.WriteLine("Source inputs changed during verification; results are invalid"); }
await File.WriteAllTextAsync(Path.Combine(output, "evidence.json"), JsonSerializer.Serialize(new { Utc = DateTime.UtcNow, Runtime = Environment.Version.ToString(), Mode = m4 ? "M4" : m3 ? "M3" : "M1", PhysicalGpuRequested = physicalGpuRequested, SoftwareGpuAllowed = softwareGpu, DesktopRequested = args.Contains("--desktop"), Results = results, SourcesUnchanged = unchanged, SourceHashesBefore = before, SourceHashesAfter = after }, new JsonSerializerOptions { WriteIndented = true }));
return failures == 0 ? 0 : 1;


static SortedDictionary<string, string> CaptureHashes(string root)
{
    var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
    foreach (var file in Sources(root))
    {
        using var stream = File.OpenRead(file);
        hashes[Path.GetRelativePath(root, file).Replace('\\', '/')] = Convert.ToHexString(SHA256.HashData(stream));
    }
    return hashes;
}
static IEnumerable<string> Sources(string directory)
{
    foreach (var file in Directory.EnumerateFiles(directory))
    {
        // Evidence snapshots are outputs, not build inputs: hashing a prior snapshot into its replacement is recursive.
        if (Path.GetFileName(file) is "m1-source-hashes.json" or "decision-source-hashes.json") continue;
        if (Path.GetFileName(file) == ".editorconfig" || Path.GetExtension(file) is ".cs" or ".csproj" or ".sdoc" or ".json" or ".wgsl" or ".props" or ".targets" or ".slnx" or ".manifest" or ".yml" or ".yaml"
            or ".ttf" or ".otf" or ".axaml" or ".resx" or ".png" or ".svg" or ".ico" or ".txt") yield return file;
    }
    foreach (var child in Directory.EnumerateDirectories(directory))
    {
        if (Path.GetFileName(child) is "bin" or "obj" or ".git" or ".superpowers" or ".stryker-tmp" or "artifacts") continue;
        foreach (var file in Sources(child)) yield return file;
    }
}
/// <summary>An external verification action with its exact expected process outcome.</summary>
internal sealed record Step(string Name, string[] Arguments, int ExpectedExit = 0);
