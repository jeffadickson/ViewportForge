namespace ViewportForge.Engineering;
/// <summary>Horizontal drag in logical pixels; positive moves data to the right.</summary>
public readonly record struct PanCommand(double PixelDelta);
/// <summary>Positive scale multiplier anchored at a logical pixel.</summary>
public readonly record struct ZoomCommand(double AnchorPixel, double Factor);
/// <summary>Cursor lookup at a logical pixel.</summary>
public readonly record struct CursorCommand(double Pixel);
/// <summary>Immutable double camera. Coordinates are rebased before scaling; IEEE double input precision remains the limit.</summary>
public sealed class Camera1D
{
    /// <summary>World coordinate at viewport midpoint.</summary>
    public double Center
    {
        get;
    }
    /// <summary>Logical pixels per world unit.</summary>
    public double PixelsPerUnit
    {
        get;
    }
    /// <summary>Constructs a finite camera with strictly positive finite scale.</summary>
    public Camera1D(double center, double pixelsPerUnit)
    {
        Check(center);
        Check(pixelsPerUnit);
        if (pixelsPerUnit <= 0)
            throw new ArgumentOutOfRangeException(nameof(pixelsPerUnit));
        Center = center;
        PixelsPerUnit = pixelsPerUnit;
    }
    /// <summary>Converts after subtraction of the nearby world origin.</summary>
    public double WorldToScreen(double world, double width)
    {
        Check(world);
        Width(width);
        return Finite((world - Center) * PixelsPerUnit + width / 2);
    }
    /// <summary>Converts a logical pixel to a double world coordinate.</summary>
    public double ScreenToWorld(double pixel, double width)
    {
        Check(pixel);
        Width(width);
        return Finite(Center + (pixel - width / 2) / PixelsPerUnit);
    }
    /// <summary>Returns a new camera after a finite horizontal drag.</summary>
    public Camera1D Apply(PanCommand command)
    {
        Check(command.PixelDelta);
        return new(Finite(Center - command.PixelDelta / PixelsPerUnit), PixelsPerUnit);
    }
    /// <summary>Returns a new camera preserving the anchor within floating point precision.</summary>
    public Camera1D Apply(ZoomCommand command, double width)
    {
        Check(command.Factor);
        if (command.Factor <= 0)
            throw new ArgumentOutOfRangeException(nameof(command));
        double anchor = ScreenToWorld(command.AnchorPixel, width);
        double scale = Finite(PixelsPerUnit * command.Factor);
        return new(Finite(anchor - (command.AnchorPixel - width / 2) / scale), scale);
    }
    /// <summary>Resolves a typed cursor lookup without modifying the camera.</summary>
    public double Apply(CursorCommand command, double width) => ScreenToWorld(command.Pixel, width);
    private static void Width(double width)
    {
        Check(width);
        if (width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
    }
    private static void Check(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value));
    }
    private static double Finite(double value)
    {
        Check(value);
        return value;
    }
}
/// <summary>Exact half-open sample interval; NaN extrema mean no known sample. Unknowns are never substituted with zero.</summary>
public readonly record struct EnvelopeBucket(int Start, int EndExclusive, double Minimum, double Maximum, int UnknownCount);
/// <summary>Immutable uniform-sample snapshot with binary block summaries. Construction uses O(N) memory/time; range bins use O(log N) summaries.</summary>
public sealed class UniformWaveform
{
    private const int BlockSize = 64;
    private readonly double[] samples;
    private readonly Summary[][] levels;
    private readonly record struct Summary(double Minimum, double Maximum, int UnknownCount);
    /// <summary>Number of equally spaced sample indices; no physical time unit is implied.</summary>
    public int Count => samples.Length;
    /// <summary>Raw data and summary array payload bytes; excludes CLR object/array headers and transient construction list.</summary>
    public long StorageBytes
    {
        get;
    }
    /// <summary>Copies caller samples. NaN is unknown; infinity is rejected. No streaming mutation is supported.</summary>
    public UniformWaveform(ReadOnlySpan<double> source)
    {
        samples = source.ToArray();
        foreach (double v in samples)
        if (double.IsInfinity(v))
            throw new ArgumentOutOfRangeException(nameof(source));
        // Coarse leaves keep summary overhead below one byte/sample; exact partial boundaries scan at most 126 samples.
        var list = new List<Summary[]>();
        var leaves = new Summary[(int)(((long)Count + BlockSize - 1) / BlockSize)];
        for (int i = 0; i < leaves.Length; i++)
            leaves[i] = Scan(i * BlockSize, (int)Math.Min(Count, ((long)i + 1) * BlockSize));
        list.Add(leaves);
        long bytes = (long)Count * sizeof(double) + (long)leaves.Length * 24;
        while (list[^1].Length > 1)
        {
            var prev = list[^1];
            var next = new Summary[(prev.Length + 1) / 2];
            for (int i = 0; i < next.Length; i++)
                next[i] = 2 * i + 1 < prev.Length ? Merge(prev[2 * i], prev[2 * i + 1]) : prev[2 * i];
            list.Add(next);
            bytes += (long)next.Length * 24;
        }
        levels = list.ToArray();
        StorageBytes = bytes;
    } /// <summary>Writes min/max bins into caller storage. For B=min(length,capacity), bin i is [start+floor(i*length/B),start+floor((i+1)*length/B)). Empty queries write nothing.</summary>
    public int WriteEnvelope(int startInclusive, int endExclusive, Span<EnvelopeBucket> output)
    {
        if (startInclusive < 0 || endExclusive < startInclusive || endExclusive > Count)
            throw new ArgumentOutOfRangeException(nameof(startInclusive));
        int length = endExclusive - startInclusive, bins = Math.Min(length, output.Length);
        for (int i = 0; i < bins; i++)
        {
            int start = startInclusive + (int)((long)i * length / bins), end = startInclusive + (int)((long)(i + 1) * length / bins);
            output[i] = Query(start, end);
        }
        return bins;
    }
    private EnvelopeBucket Query(int start, int end)
    {
        var result = new Summary(double.NaN, double.NaN, 0);
        int cursor = start;
        int prefixEnd = (int)Math.Min(end, ((long)start + BlockSize - 1) / BlockSize * BlockSize);
        result = Merge(result, Scan(cursor, prefixEnd));
        cursor = prefixEnd;
        while ((long)cursor + BlockSize <= end)
        {
            int block = cursor / BlockSize, level = 0;
            while (level + 1 < levels.Length && ((long)block % (1L << (level + 1))) == 0 && ((long)BlockSize << (level + 1)) <= end - cursor)
                level++;
            result = Merge(result, levels[level][block >> level]);
            cursor += (BlockSize << level);
        }
        result = Merge(result, Scan(cursor, end));
        return new(start, end, result.Minimum, result.Maximum, result.UnknownCount);
    }
    private Summary Scan(int start, int end)
    {
        var result = new Summary(double.NaN, double.NaN, 0);
        for (int i = start; i < end; i++)
        {
            double v = samples[i];
            result = Merge(result, new(v, v, double.IsNaN(v) ? 1 : 0));
        }
        return result;
    }
    private static Summary Merge(Summary a, Summary b) => new(Min(a.Minimum, b.Minimum), Max(a.Maximum, b.Maximum), a.UnknownCount + b.UnknownCount);
    private static double Min(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Min(a, b);
    private static double Max(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b);
}
