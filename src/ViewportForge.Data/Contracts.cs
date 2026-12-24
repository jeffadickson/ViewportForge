namespace ViewportForge.Data;
/// <summary>Exact half-open sample summary. NaN extrema denote no known samples; zero extrema are positive zero.</summary>
public readonly record struct AnalogBucket(long Start, long EndExclusive, double Minimum, double Maximum, long UnknownCount);
/// <summary>Fixed immutable double samples with finite nondecreasing time offsets relative to TimeOrigin.</summary>
public interface IAnalogSource : IDisposable
{
    /// <summary>Number of samples.</summary>
    long Count { get; }
    /// <summary>Finite time origin.</summary>
    double TimeOrigin { get; }
    /// <summary>Owned sample/offset storage in bytes; excludes object headers.</summary>
    long StorageBytes { get; }
    /// <summary>Reads one sample; NaN represents unknown.</summary>
    double Read(long index);
    /// <summary>Copies samples without exposing internal storage.</summary>
    void CopySamples(long start, Span<double> destination);
    /// <summary>Gets the relative time offset for a sample.</summary>
    double GetTimeOffset(long index);
    /// <summary>Returns the first index whose offset is at least the finite argument, or Count.</summary>
    long LowerBound(double offset);
}
/// <summary>Exact immutable summary view borrowing its Source.</summary>
public interface IAnalogEnvelope
{
    /// <summary>Borrowed source, which must outlive this index.</summary>
    IAnalogSource Source { get; }
    /// <summary>Owned summary storage, excluding the borrowed source.</summary>
    long StorageBytes { get; }
    /// <summary>Summarizes the half-open range, allowing empty ranges.</summary>
    AnalogBucket Query(long start, long end);
    /// <summary>Writes up to output.Length nonempty equal-index bins using exact integer partitioning.</summary>
    int WriteEnvelope(long start, long end, Span<AnalogBucket> output);
}
