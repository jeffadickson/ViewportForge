using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using ViewportForge.Data;

try
{
    if (args.Length is < 1 or > 4 || (args.Length == 4 && args[3] != "--reuse")) throw new ArgumentException("Usage: DigitalDataProbe <existing-output-directory> [count=1000000] [iterations=240] [--reuse]");
    string directory = Path.GetFullPath(args[0]);
    if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
    long count = args.Length > 1 ? long.Parse(args[1], CultureInfo.InvariantCulture) : 1_000_000;
    int iterations = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 240;
    if (count is < 65536 or > 1_000_000_000 || iterations is < 1 or > 100000) throw new ArgumentOutOfRangeException(nameof(args));
    string path = Path.Combine(directory, $"digital-v1-{count}.le32"); bool generated = args.Length != 4;
    var clock = Stopwatch.StartNew();
    if (generated) Fixture.Generate(path, count);
    else if (!File.Exists(path) || new FileInfo(path).Length != count * 32) throw new InvalidDataException("Reuse fixture length differs.");
    double generationMs = clock.Elapsed.TotalMilliseconds;
    clock.Restart(); var oracle = Fixture.Scan(path, count); double oracleMs = clock.Elapsed.TotalMilliseconds;
    clock.Restart(); using var source = new MappedDigitalSource(path, count, 8, long.MinValue + count - 1); double validationMs = clock.Elapsed.TotalMilliseconds;
    clock.Restart(); var index = new DigitalEnvelopeIndex(source); double indexMs = clock.Elapsed.TotalMilliseconds;
    Fixture.Equal(oracle.Full, index.Query(long.MinValue, (Int128)long.MinValue + count));
    for (int i = 0; i < 4096; i++) Fixture.Equal(oracle.Bins[i], index.Query(long.MinValue + count * i / 4096, (Int128)long.MinValue + count * (i + 1) / 4096));
    // Narrow windows cross state spikes, hierarchy boundaries and the final inclusive tick.
    foreach (long center in new[] { 0L, 31, 37, 63, 64, 65535, count / 2, count - 1 })
    {
        long a = Math.Max(0, center - 2), b = Math.Min(count, center + 3);
        Fixture.Equal(Fixture.ScanRange(path, a, b), index.Query(long.MinValue + a, (Int128)long.MinValue + b));
        if (source.UpperBound(long.MinValue + center) != center + 1 || source.GetEvent(center) != new DigitalEvent(long.MinValue + center, Fixture.Value(center))) throw new InvalidDataException("Exact tick lookup differs.");
    }
    if (index.Query(source.LastTick, source.LastTick).HasValue || source.TryGetValue(source.LastTick + 1, out _)) throw new InvalidDataException("Empty/outside query failed.");
    var warm = new double[100]; Measurement.Run(index, count, warm, false, out _, out _);
    var times = new double[iterations]; Measurement.Run(index, count, times, false, out long bytes, out ulong checksum);
    Measurement.Run(index, count, new double[1], true, out long control, out _);
    if (bytes != 0 || control <= 0) throw new InvalidDataException("Allocation regression or positive control failed.");
    using var process = Process.GetCurrentProcess(); process.Refresh();
    string binary = Path.Combine(AppContext.BaseDirectory, "ViewportForge.Data.dll"); if (!File.Exists(binary)) binary = Environment.ProcessPath!;
    var report = new ProbeReport(DateTimeOffset.UtcNow, RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
        count, generated, path, source.FirstTick.ToString(CultureInfo.InvariantCulture), source.LastTick.ToString(CultureInfo.InvariantCulture), generationMs, oracleMs, validationMs, indexMs,
        source.StorageBytes, index.StorageBytes, process.WorkingSet64, process.PrivateMemorySize64, GC.GetTotalMemory(false), Measurement.Summarize(times, bytes, checksum), control,
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(binary))),
        "CPU-only. Query timing is 4096 exact time bins over a panning one-eighth extent; excludes geometry, GPU, queue completion and presentation. Fixture generation and oracle use <=65536-event buffers. Oracle sequentially decodes little-endian records, verifies every record against canonical formula, and independently ORs state presence plus leading value. Payload excludes object headers/native mapping metadata. Process working/private memory includes unrelated runtime allocations and mapped residency; raw native allocation bytes unmeasured. Shared workstation contention uncontrolled. No memory cap or RAM gate imposed.");
    string json = JsonSerializer.Serialize(report, ProbeJson.Default.ProbeReport);
    File.WriteAllText(Path.Combine(directory, $"digital-{(RuntimeFeature.IsDynamicCodeSupported ? "managed" : "aot")}-{count}{(generated ? "" : "-reuse")}.json"), json);
    Console.WriteLine(json); return 0;
}
catch (Exception error) when (error is not OutOfMemoryException and not AccessViolationException)
{
    Console.Error.WriteLine($"Digital qualification failed: {error.GetType().Name}: {error.Message}"); return 1;
}

/// <summary>Bounded canonical fixture and independent file-decoding oracle; no source/index lookup is used by the oracle.</summary>
internal static class Fixture
{
    internal static DigitalValue Value(long i) => i % 31 == 0 ? new(0, 255, 0) : i % 37 == 0 ? new(0, 0, 255) : new((ulong)i & 255, 0, 0);
    internal static void Generate(string path, long count)
    {
        byte[] buffer = new byte[65536 * 32];
        // Never overwrite an unknown existing fixture. --reuse validates every record.
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.SequentialScan);
        for (long start = 0; start < count; start += 65536)
        {
            int length = (int)Math.Min(65536, count - start);
            for (int j = 0; j < length; j++)
            {
                long i = start + j; var value = Value(i); Span<byte> record = buffer.AsSpan(j * 32, 32);
                BinaryPrimitives.WriteInt64LittleEndian(record, long.MinValue + i);
                BinaryPrimitives.WriteUInt64LittleEndian(record[8..], value.Ones); BinaryPrimitives.WriteUInt64LittleEndian(record[16..], value.Unknown); BinaryPrimitives.WriteUInt64LittleEndian(record[24..], value.HighImpedance);
            }
            stream.Write(buffer.AsSpan(0, length * 32));
        }
        stream.Flush(true);
    }
    internal static (DigitalEnvelope Full, DigitalEnvelope[] Bins) Scan(string path, long count)
    {
        var bins = new DigitalEnvelope[4096]; var full = new Accumulator(); var bin = new Accumulator(); byte[] buffer = new byte[65536 * 32]; int bi = 0;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
        if (stream.Length != count * 32) throw new InvalidDataException("Fixture length differs.");
        for (long start = 0; start < count; start += 65536)
        {
            int length = (int)Math.Min(65536, count - start); stream.ReadExactly(buffer.AsSpan(0, length * 32));
            for (int j = 0; j < length; j++)
            {
                long i = start + j; ReadOnlySpan<byte> record = buffer.AsSpan(j * 32, 32); var value = Decode(record);
                if (BinaryPrimitives.ReadInt64LittleEndian(record) != long.MinValue + i || value != Value(i)) throw new InvalidDataException($"Noncanonical fixture at event {i}.");
                full.Add(value); bin.Add(value);
                if (i + 1 == count * (bi + 1) / 4096) { bins[bi++] = bin.Envelope; bin = new(); }
            }
        }
        if (bi != 4096) throw new InvalidDataException("Oracle partition did not terminate.");
        return (full.Envelope, bins);
    }
    internal static DigitalEnvelope ScanRange(string path, long a, long b)
    {
        using var stream = File.OpenRead(path); stream.Position = a * 32; Span<byte> record = stackalloc byte[32]; var result = new Accumulator();
        for (long i = a; i < b; i++) { stream.ReadExactly(record); result.Add(Decode(record)); } return result.Envelope;
    }
    private static DigitalValue Decode(ReadOnlySpan<byte> record) => new(BinaryPrimitives.ReadUInt64LittleEndian(record[8..]), BinaryPrimitives.ReadUInt64LittleEndian(record[16..]), BinaryPrimitives.ReadUInt64LittleEndian(record[24..]));
    internal static void Equal(DigitalEnvelope expected, DigitalEnvelope actual) { if (expected != actual) throw new InvalidDataException($"Independent oracle mismatch: {expected} != {actual}"); }
    private struct Accumulator
    {
        private long count; private DigitalValue first; private ulong zero, one, unknown, high;
        internal void Add(DigitalValue value) { if (count++ == 0) first = value; zero |= 255 & ~(value.Ones | value.Unknown | value.HighImpedance); one |= value.Ones; unknown |= value.Unknown; high |= value.HighImpedance; }
        internal readonly DigitalEnvelope Envelope => new(count != 0, first, Math.Max(0, count - 1), zero, one, unknown, high);
    }
}
/// <summary>Assertion-free, non-inlined allocation measurement with an escaping allocation positive control.</summary>
internal static class Measurement
{
    private static object? escaped;
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Run(DigitalEnvelopeIndex index, long count, double[] times, bool control, out long bytes, out ulong checksum)
    {
        checksum = 0; long length = count / 8, travel = count - length; long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < times.Length; i++)
        {
            long offset = i * 104729L % travel; long stamp = Stopwatch.GetTimestamp();
            for (int bin = 0; bin < 4096; bin++)
            {
                long start = long.MinValue + offset + length * bin / 4096; Int128 end = (Int128)long.MinValue + offset + length * (bin + 1) / 4096;
                var value = index.Query(start, end); checksum ^= value.SeenOne + (ulong)value.TransitionCount;
            }
            if (control) escaped = new byte[128]; times[i] = Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
        }
        bytes = GC.GetAllocatedBytesForCurrentThread() - before; GC.KeepAlive(escaped);
    }
    internal static TimingReport Summarize(double[] times, long bytes, ulong checksum)
    {
        Array.Sort(times); double P(double p) => times[(int)Math.Ceiling(times.Length * p) - 1]; return new(times.Length, P(.5), P(.95), P(.99), times[^1], bytes, checksum);
    }
}
internal sealed record TimingReport(int Iterations, double P50Milliseconds, double P95Milliseconds, double P99Milliseconds, double WorstMilliseconds, long CurrentThreadAllocatedBytes, ulong Checksum);
internal sealed record ProbeReport(DateTimeOffset Utc, string Runtime, string OS, long Count, bool Generated, string File, string FirstTick, string LastTick, double GenerateMilliseconds, double OracleMilliseconds, double MapValidationMilliseconds, double IndexBuildMilliseconds, long SourcePayloadBytes, long IndexPayloadBytes, long ProcessWorkingSetBytes, long ProcessPrivateBytes, long ManagedHeapBytes, TimingReport Queries4096Bins, long AllocationPositiveControlBytes, string MeasuredBinarySha256, string Limitations);
[JsonSerializable(typeof(ProbeReport))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal partial class ProbeJson : JsonSerializerContext;
