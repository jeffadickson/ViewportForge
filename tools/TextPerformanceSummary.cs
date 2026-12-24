// .NET 10 file-based application; publish with `dotnet publish ... -p:PublishAot=true`.
// Uses explicit JSON access/writes so Native AOT needs no reflection metadata.
using System.Globalization;
using System.Text;
using System.Text.Json;

const double Budget = 1000.0 / 120;
const string Header = "case,scenario,round,backend,sample,milliseconds,allocatedBytes,visibleQuads";
string[] backends = ["skia-cpu", "skia-gpu", "skia-native-cpu", "skia-native-gpu", "webgpu"];
string[] scenarios = ["static", "moving", "changing", "clear"];
string[] cases = ["1280x720-16px-256", "1280x720-16px-4096", "3840x2160-16px-256", "3840x2160-16px-4096", "3840x2160-32px-256", "3840x2160-32px-4096", "7680x4320-32px-4096", "320x120-16px-58", "320x120-32px-58"];
try
{
    if (args.Length == 1 && args[0] == "--self-test")
    {
        double[] ordered = Enumerable.Range(1, 100).Select(x => (double)x).ToArray();
        if (Rank(ordered, .5) != 50 || Rank(ordered, .95) != 95 || Rank(ordered, .99) != 99 || ordered[^1] != 100)
            throw new InvalidOperationException("Analytical nearest-rank test failed.");
        Reject(() => CheckHeader("Case,scenario,round,backend,sample,milliseconds,allocatedBytes,visibleQuads"));
        Reject(() => Number("NaN")); Reject(() => Number("Infinity")); Reject(() => Number("-1"));
        Reject(() => ValidateCount(11, 10)); Reject(() => ValidateCount(241, 10));
        Reject(() => ValidateCount(12, 9)); Reject(() => ValidateCount(12, 61));
        ValidateCount(12, 10); ValidateCount(240, 60);
        CheckHeader(Header);
        Console.WriteLine("Self-test passed: analytical ranks, exact header and invalid numerical input.");
        return 0;
    }
    if (args.Length != 2 || !Directory.Exists(args[0]) || !Directory.Exists(args[1]))
        throw new ArgumentException("Usage: TextPerformanceSummary.cs <existing-input-directory> <existing-output-directory> | --self-test");
    var groups = new Dictionary<Key, List<Row>>();
    using (var reader = File.OpenText(Path.Combine(args[0], "samples.csv")))
    {
        CheckHeader(reader.ReadLine());
        int lineNumber = 1;
        while (reader.ReadLine() is { } line)
        {
            lineNumber++;
            string[] cells = line.Split(',');
            if (cells.Length != 8) throw new InvalidDataException($"CSV line {lineNumber}: expected eight fields.");
            var key = new Key(cells[0], cells[1], Integer(cells[2]), cells[3]);
            if (!cases.Contains(key.Case) || !scenarios.Contains(key.Scenario) || !backends.Contains(key.Backend) || key.Round is < 0 or > 2)
                throw new InvalidDataException($"CSV line {lineNumber}: unknown matrix entry.");
            if (!groups.TryGetValue(key, out var rows)) groups.Add(key, rows = []);
            int sample = Integer(cells[4]), visible = Integer(cells[7]);
            long bytes = long.Parse(cells[6], NumberStyles.None, CultureInfo.InvariantCulture);
            if (sample != rows.Count || visible is < 0 or > 4096 || bytes < 0)
                throw new InvalidDataException($"CSV line {lineNumber}: sample sequence or bounds failed.");
            rows.Add(new(Number(cells[5]), bytes, visible));
        }
    }
    // Completeness is required before aggregation; missing GPU paths cannot silently qualify.
    foreach (string c in cases) foreach (string s in scenarios) foreach (string b in backends) for (int r = 0; r < 3; r++)
        if (!groups.ContainsKey(new(c, s, r, b))) throw new InvalidDataException($"Missing expected series {c}/{s}/{r}/{b}.");
    using var reports = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[0], "results.json")));
    var checkedKeys = new HashSet<Key>();
    foreach (var report in reports.RootElement.EnumerateArray())
    {
        var key = new Key(Text(report, "Case"), Text(report, "Scenario"), report.GetProperty("Round").GetInt32(), Text(report, "Backend"));
        if (!checkedKeys.Add(key) || !groups.TryGetValue(key, out var rows)) throw new InvalidDataException($"Duplicate or unknown JSON series {key}.");
        ValidateCount(report.GetProperty("MeasuredFrames").GetInt32(), report.GetProperty("ActualWarmupFrames").GetInt32());
        var sorted = rows.Select(x => x.Ms).Order().ToArray();
        Equal(report, "P50", Rank(sorted, .5)); Equal(report, "P95", Rank(sorted, .95));
        Equal(report, "P99", Rank(sorted, .99)); Equal(report, "Worst", sorted[^1]);
        if (report.GetProperty("EveryFrameWithin120HzBudget").GetBoolean() != (sorted[^1] <= Budget))
            throw new InvalidDataException($"CSV/JSON exact 120Hz budget flag mismatch: {key}.");
        if (report.GetProperty("MeasuredFrames").GetInt32() != rows.Count ||
            report.GetProperty("CurrentThreadAllocatedBytes").GetInt64() != SumBytes(rows) ||
            report.GetProperty("VisibleQuads").GetInt32() != rows[^1].Visible)
            throw new InvalidDataException($"CSV/JSON count, allocation or final visibility mismatch: {key}.");
    }
    if (checkedKeys.Count != groups.Count) throw new InvalidDataException("JSON omits CSV series.");
    var markdown = new StringBuilder("# Text timing summary\n\nCSV and JSON round statistics cross-checked. Nearest-rank percentiles pool all three rounds; they do not average percentiles. Budget is exactly 1000/120 ms (approximately 8.33 ms). Completion timings exclude presentation. Allocations count the current managed thread only. Native/driver allocations remain unmeasured.\n\n| Case | Scenario | Backend | N | N/round min–max | p50 ms | p95 ms | p99 ms | Worst ms | Allocated bytes | Visible min–max | p99 ≤120Hz budget | All ≤120Hz budget |\n|---|---|---|---:|---|---:|---:|---:|---:|---:|---|---|---|\n");
    using (var output = File.Create(Path.Combine(args[1], "summary.json")))
    using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true }))
    {
        writer.WriteStartObject(); writer.WriteNumber("BudgetMilliseconds", Budget); writer.WriteNumber("CrossCheckedRounds", checkedKeys.Count);
        writer.WriteString("PercentileMethod", "nearest-rank pooled across three rounds"); writer.WriteStartArray("Series");
        foreach (string c in cases) foreach (string s in scenarios) foreach (string b in backends)
        {
            var rounds = Enumerable.Range(0, 3).Select(r => groups[new(c, s, r, b)]).ToArray();
            var rows = rounds.SelectMany(x => x).ToArray(); var sorted = rows.Select(x => x.Ms).Order().ToArray();
            double p50 = Rank(sorted, .5), p95 = Rank(sorted, .95), p99 = Rank(sorted, .99), worst = sorted[^1];
            int minN = rounds.Min(x => x.Count), maxN = rounds.Max(x => x.Count), minVisible = rows.Min(x => x.Visible), maxVisible = rows.Max(x => x.Visible);
            long bytes = SumBytes(rows);
            writer.WriteStartObject(); writer.WriteString("Case", c); writer.WriteString("Scenario", s); writer.WriteString("Backend", b);
            writer.WriteNumber("N", rows.Length); writer.WriteNumber("MinFramesPerRound", minN); writer.WriteNumber("MaxFramesPerRound", maxN);
            writer.WriteNumber("P50", p50); writer.WriteNumber("P95", p95); writer.WriteNumber("P99", p99); writer.WriteNumber("Worst", worst);
            writer.WriteNumber("CurrentThreadAllocatedBytes", bytes); writer.WriteNumber("AllocatedBytesPerFrame", (double)bytes / rows.Length);
            writer.WriteNumber("VisibleMin", minVisible); writer.WriteNumber("VisibleMax", maxVisible);
            writer.WriteBoolean("P99Within120HzBudget", p99 <= Budget); writer.WriteBoolean("AllFramesWithin120HzBudget", worst <= Budget); writer.WriteEndObject();
            markdown.Append(CultureInfo.InvariantCulture, $"| {c} | {s} | {b} | {rows.Length} | {minN}–{maxN} | {p50:F4} | {p95:F4} | {p99:F4} | {worst:F4} | {bytes} | {minVisible}–{maxVisible} | {p99 <= Budget} | {worst <= Budget} |\n");
        }
        writer.WriteEndArray(); writer.WriteEndObject();
    }
    File.WriteAllText(Path.Combine(args[1], "summary.md"), markdown.ToString());
    Console.WriteLine($"Validated {groups.Count} round series; wrote summary.json and summary.md.");
    return 0;
}
catch (Exception exception) { Console.Error.WriteLine(exception.Message); return 1; }

// Input numbers are invariant and finite. Empty/malformed fields are never treated as zero.
static double Number(string value)
{
    double number = double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
    if (!double.IsFinite(number) || number < 0) throw new InvalidDataException("Expected a finite nonnegative number.");
    return number;
}
static int Integer(string value) => int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
// Full qualification excludes the intentionally shorter quick-mode series.
static void ValidateCount(int frames, int warmup)
{
    if (frames is < 12 or > 240 || warmup is < 10 or > 60)
        throw new InvalidDataException("Full qualification requires 12..240 measured and 10..60 warmup frames.");
}
static void CheckHeader(string? value) { if (value != Header) throw new InvalidDataException("CSV header differs from the exact supported schema."); }
static double Rank(double[] sorted, double fraction) => sorted[(int)Math.Ceiling(sorted.Length * fraction) - 1];
static string Text(JsonElement element, string name) => element.GetProperty(name).GetString() ?? throw new InvalidDataException($"Null {name}.");
static long SumBytes(IEnumerable<Row> rows) { long sum = 0; foreach (var row in rows) sum = checked(sum + row.Bytes); return sum; }
static void Equal(JsonElement report, string name, double expected)
{
    double actual = report.GetProperty(name).GetDouble();
    if (!double.IsFinite(actual) || Math.Abs(actual - expected) > 1e-9) throw new InvalidDataException($"CSV/JSON {name} mismatch.");
}
static void Reject(Action action)
{
    try { action(); } catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException) { return; }
    throw new InvalidOperationException("Negative self-test unexpectedly accepted input.");
}
internal readonly record struct Key(string Case, string Scenario, int Round, string Backend);
internal readonly record struct Row(double Ms, long Bytes, int Visible);
