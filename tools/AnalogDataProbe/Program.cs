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
// Fixed immutable file fixture; all measurements are CPU data preparation, never GPU/display timings.
if (args.Length < 1) throw new ArgumentException("Usage: AnalogDataProbe <existing-output-directory> [count=100000000] [iterations=1000] [--reuse]");
string directory = Path.GetFullPath(args[0]);
if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);
long count = args.Length > 1 ? long.Parse(args[1], CultureInfo.InvariantCulture) : 100_000_000;
int iterations = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 1000;
if (count < 65536 || count > 1_000_000_000 || iterations < 1 || iterations > 100000) throw new ArgumentOutOfRangeException(nameof(args));
if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Fixture uses little-endian float64.");
const int bins = 4096;
string path = Path.Combine(directory, $"analog-v1-{count}.f64");
var watch = Stopwatch.StartNew();
bool generated = !args.Contains("--reuse", StringComparer.Ordinal);
if (generated) Fixture.Generate(path, count);
else if (!File.Exists(path) || new FileInfo(path).Length != count * 8) throw new InvalidDataException("Reuse file has the wrong length.");
double generateMs = watch.Elapsed.TotalMilliseconds;
watch.Restart();
var oracle = Fixture.Scan(path, count, bins);
double oracleMs = watch.Elapsed.TotalMilliseconds;
if (oracle.Full.Minimum != -1e6 || oracle.Full.Maximum != 1e6 || oracle.Full.UnknownCount != Fixture.ExpectedUnknown(count)) throw new InvalidDataException("Fixture extrema/unknown-count contract failed.");
watch.Restart();
using var source = new MappedAnalogSource(path, count, 1e-6, 1e12);
double mapValidationMs = watch.Elapsed.TotalMilliseconds;
watch.Restart();
var scalar = new AnalogEnvelopeIndex(source, useSimd: false);
double scalarBuildMs = watch.Elapsed.TotalMilliseconds;
watch.Restart();
var simd = new AnalogEnvelopeIndex(source, useSimd: true);
double simdBuildMs = watch.Elapsed.TotalMilliseconds;
Fixture.Equal(oracle.Full, scalar.Query(0, count));
Fixture.Equal(oracle.Full, simd.Query(0, count));
var output = new AnalogBucket[bins];
foreach (var index in new[] { scalar, simd })
{
 if (index.WriteEnvelope(0, count, output) != bins) throw new InvalidDataException("Wrong bin count.");
 for (int i = 0; i < bins; i++) Fixture.Equal(oracle.Bins[i], output[i]);
 foreach (long center in new[] { 0, 64, 65535, count / 3, count / 2, count - 1 })
 {
  long a = Math.Max(0, center - 65), b = Math.Min(count, center + 66);
  Fixture.Equal(Fixture.ScanRange(path, a, b), index.Query(a, b));
 }
}
// Warm tiered code and mapped pages outside the measured counters.
var warmTimes = new double[100];
Measurement.Run(simd, output, warmTimes, out _, out _, false);
var scalarTimes = new double[iterations];
Measurement.Run(scalar, output, scalarTimes, out long scalarBytes, out double scalarChecksum, false);
var simdTimes = new double[iterations];
Measurement.Run(simd, output, simdTimes, out long simdBytes, out double simdChecksum, false);
var controlTimes = new double[1];
Measurement.Run(simd, output, controlTimes, out long allocationControl, out _, true);
if (allocationControl <= 0) throw new InvalidDataException("Allocation counter positive control failed.");
if (scalarChecksum != simdChecksum) throw new InvalidDataException("Measured query checksums differ.");
if (scalarBytes != 0 || simdBytes != 0) throw new InvalidDataException("Warmed query unexpectedly allocated.");
long? workingSet = null;
try { using var process = Process.GetCurrentProcess(); process.Refresh(); workingSet = process.WorkingSet64; } catch (PlatformNotSupportedException) { }
string binaryPath = Path.Combine(AppContext.BaseDirectory, "ViewportForge.Data.dll");
if (!File.Exists(binaryPath)) binaryPath = Environment.ProcessPath ?? throw new InvalidOperationException("No executable path.");
var report = new ProbeReport(
 DateTimeOffset.UtcNow, RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
 RuntimeInformation.ProcessArchitecture.ToString(), System.Numerics.Vector.IsHardwareAccelerated, System.Numerics.Vector<double>.Count,
 count, bins, generated, path, source.TimeOrigin, source.GetTimeOffset(count - 1),
 generateMs, oracleMs, mapValidationMs, scalarBuildMs, simdBuildMs,
 source.StorageBytes, scalar.StorageBytes, simd.StorageBytes, workingSet,
 oracle.Full, Measurement.Summarize(scalarTimes, scalarBytes, scalarChecksum), Measurement.Summarize(simdTimes, simdBytes, simdChecksum), allocationControl,
 Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(binaryPath))),
 "CPU-only; StorageBytes excludes object headers, native mapping metadata and residency. WorkingSet64 is process-wide, not a native allocation measurement. Query timings include exact 4096-bin CPU preparation, exclude file generation/index build/rendering/presentation. SIMD/scalar hierarchy queries share the same exact query implementation; the build reduction differs. Oracle is an independent sequential file scan. Reuse checks known spike extrema/unknown counts and performs exact oracle comparisons; it does not hash all fixture bytes. Host qualification ran alongside other build/mutation work, so contention can affect timings. AOT portable x64 and JIT may use different Vector<double> widths."
);
string json = JsonSerializer.Serialize(report, ProbeJson.Default.ProbeReport);
string flavor = RuntimeFeature.IsDynamicCodeSupported ? "managed" : "aot";
File.WriteAllText(Path.Combine(directory, $"analog-{flavor}-{count}{(generated ? "" : "-reuse")}.json"), json);
Console.WriteLine(json);
return 0;
}
catch (Exception error) when (error is not OutOfMemoryException and not AccessViolationException)
{
 Console.Error.WriteLine($"Analog data qualification failed: {error.GetType().Name}: {error.Message}");
 return 1;
}

/// <summary>Reproducible bounded-buffer synthetic data and independent scalar file oracle.</summary>
internal static class Fixture
{
 internal static long ExpectedUnknown(long count)
 {
  bool UnknownAt(long i) => i == 0 || i == 65535 || i == count - 1 || i % 1_000_003 == 0;
  long unknown = (count - 1) / 1_000_003 + 1;
  if (65535 % 1_000_003 != 0) unknown++;
  if (count - 1 != 65535 && (count - 1) % 1_000_003 != 0) unknown++;
  if (UnknownAt(count / 3)) unknown--; if (UnknownAt(count / 2)) unknown--;
  return unknown;
 }
 internal static void Generate(string path, long count)
 {
  var buffer = new double[65536];
  using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536, FileOptions.SequentialScan);
  for (long start = 0; start < count; start += buffer.Length)
  {
   int length = (int)Math.Min(buffer.Length, count - start);
   for (int j = 0; j < length; j++)
   {
    long i = start + j;
    // Spike and unknown locations are independent of reduction leaf boundaries.
    buffer[j] = i == count / 3 ? 1e6 : i == count / 2 ? -1e6 : i == 0 || i == 65535 || i == count - 1 || i % 1_000_003 == 0 ? double.NaN : Math.Sin(i * .0001) + .1 * Math.Cos(i * .000013);
   }
   stream.Write(MemoryMarshal.AsBytes(buffer.AsSpan(0, length)));
  }
  stream.Flush(flushToDisk: true);
 }
 internal static (AnalogBucket Full, AnalogBucket[] Bins) Scan(string path, long count, int binCount)
 {
  var result = new AnalogBucket[binCount]; var full = new Accumulator(); var bin = new Accumulator(); var buffer = new double[65536];
  int bi = 0; long binStart = 0, binEnd = (long)((Int128)count / binCount);
  using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
  for (long start = 0; start < count; start += buffer.Length)
  {
   int length = (int)Math.Min(buffer.Length, count - start);
   stream.ReadExactly(MemoryMarshal.AsBytes(buffer.AsSpan(0, length)));
   for (int j = 0; j < length; j++)
   {
    long i = start + j; full.Add(buffer[j]); bin.Add(buffer[j]);
    if (i + 1 == binEnd)
    {
     result[bi] = bin.Bucket(binStart, binEnd); bin = new(); binStart = binEnd; bi++;
     if (bi < binCount) binEnd = (long)((Int128)count * (bi + 1) / binCount);
    }
   }
  }
  if (bi != binCount) throw new InvalidDataException("Oracle partition did not terminate.");
  return (full.Bucket(0, count), result);
 }
 internal static AnalogBucket ScanRange(string path, long start, long end)
 {
  using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
  stream.Position = start * 8; var values = new double[(int)(end - start)]; stream.ReadExactly(MemoryMarshal.AsBytes(values.AsSpan()));
  var result = new Accumulator(); foreach (double value in values) result.Add(value); return result.Bucket(start, end);
 }
 internal static void Equal(AnalogBucket expected, AnalogBucket actual)
 {
  if (expected != actual) throw new InvalidDataException($"Independent oracle mismatch: expected {expected}; actual {actual}");
 }
 private struct Accumulator
 {
  private bool known; private double min, max; private long unknown;
  internal void Add(double value) { if (double.IsNaN(value)) { unknown++; return; } if (!double.IsFinite(value)) throw new InvalidDataException("Infinite fixture value."); if (!known) { min = value; max = value; known = true; } else { if (value < min) min = value; if (value > max) max = value; } }
  internal readonly AnalogBucket Bucket(long start, long end) => new(start, end, known ? min == 0 ? 0 : min : double.NaN, known ? max == 0 ? 0 : max : double.NaN, unknown);
 }
}
/// <summary>Assertion-free measurement scope with caller-owned output/timing buffers and escaping allocation control.</summary>
internal static class Measurement
{
 private static object? escaped;
 [MethodImpl(MethodImplOptions.NoInlining)]
 internal static void Run(IAnalogEnvelope index, AnalogBucket[] output, double[] timings, out long allocated, out double checksum, bool allocationControl)
 {
  long count = index.Source.Count; long length = Math.Max(output.Length, count / 8); long travel = count - length;
  checksum = 0; long before = GC.GetAllocatedBytesForCurrentThread();
  if (allocationControl) escaped = new byte[123];
  for (int i = 0; i < timings.Length; i++)
  {
   long start = travel == 0 ? 0 : (i * 104729L) % travel;
   long stamp = Stopwatch.GetTimestamp();
   index.WriteEnvelope(start, start + length, output);
   checksum += output[i % output.Length].Start + output[i % output.Length].UnknownCount;
   timings[i] = Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
  }
  allocated = GC.GetAllocatedBytesForCurrentThread() - before;
 }
 internal static TimingReport Summarize(double[] values, long bytes, double checksum)
 {
  Array.Sort(values);
  double Percentile(double p) => values[Math.Clamp((int)Math.Ceiling(values.Length * p) - 1, 0, values.Length - 1)];
  return new(values.Length, Percentile(.5), Percentile(.95), Percentile(.99), values[^1], bytes, checksum);
 }
}
internal sealed record TimingReport(int Iterations, double P50Milliseconds, double P95Milliseconds, double P99Milliseconds, double WorstMilliseconds, long ManagedCurrentThreadBytes, double Checksum);
internal sealed record ProbeReport(DateTimeOffset Utc, string Runtime, string OS, string Architecture, bool VectorHardwareAccelerated, int VectorDoubleLanes, long Count, int Bins, bool Generated, string File, double TimeOrigin, double LastOffset, double GenerateMilliseconds, double OracleMilliseconds, double MapAndValidationMilliseconds, double ScalarBuildMilliseconds, double SimdBuildMilliseconds, long SourcePayloadBytes, long ScalarIndexPayloadBytes, long SimdIndexPayloadBytes, long? ProcessWorkingSetBytes, AnalogBucket Oracle, TimingReport ScalarQueries, TimingReport SimdQueries, long AllocationPositiveControlBytes, string MeasuredBinarySha256, string Limitations);
[JsonSerializable(typeof(ProbeReport))]
[JsonSourceGenerationOptions(WriteIndented = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
internal partial class ProbeJson : JsonSerializerContext;
