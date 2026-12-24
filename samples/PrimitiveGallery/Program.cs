using ViewportForge.Gallery;

// Automation never opens dialogs; these parameters dispatch one typed command handler.
if (args.Length < 1)
{
    Console.WriteLine("PrimitiveGallery reference|skia|webgpu [width height primitives frames] [--hardware] [--clipped] [--export=path.png|path.ppm]");
    return 0;
}
try
{
    foreach (var argument in args.Skip(1))
        if (argument.StartsWith("--", StringComparison.Ordinal) && argument is not "--hardware" and not "--clipped" && !argument.StartsWith("--export=", StringComparison.Ordinal))
            throw new ArgumentException($"Unknown option: {argument}");
    var backend = args[0] switch { "reference" => BackendKind.Reference, "skia" => BackendKind.Skia, "webgpu" => BackendKind.WebGpu, _ => throw new ArgumentException("Unknown backend") };
    int Number(int index, int fallback) => args.Length > index && !args[index].StartsWith("--", StringComparison.Ordinal)
        ? int.Parse(args[index], System.Globalization.CultureInfo.InvariantCulture) : fallback;
    var export = args.FirstOrDefault(x => x.StartsWith("--export=", StringComparison.Ordinal));
    var command = new GalleryCommand(backend, Number(1, 1280), Number(2, 720), Number(3, 4096), Number(4, 120), args.Contains("--hardware"), export?[9..], args.Contains("--clipped"));
    var result = GalleryRunner.Execute(command);
    Console.WriteLine(FormattableString.Invariant($"{GalleryCommand.Identifier}: backend={backend}; status={result.Status}; boundary={result.TimingBoundary}; frames={result.Frames}; primitives={command.Count}; pixels={command.Width}x{command.Height}; p50={result.P50Milliseconds:F4}ms; p95={result.P95Milliseconds:F4}ms; p99={result.P99Milliseconds:F4}ms; worst={result.WorstMilliseconds:F4}ms; managed-current-thread={result.AllocatedBytes}B; draws={result.DrawCalls}; uploads={result.UploadedBytes}B; resource-payload={result.ResourceBytes}B; adapter={result.Adapter}"));
    return result.Status == ViewportForge.Rendering.RenderStatus.Success ? 0 : 1;
}
catch (Exception e) when (e is ArgumentException or FormatException or OverflowException or IOException or InvalidOperationException or NotSupportedException)
{
    Console.Error.WriteLine(e.Message); return 2;
}
