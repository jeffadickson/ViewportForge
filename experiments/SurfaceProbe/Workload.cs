namespace ViewportForge.Experiments;
/// <summary>Normalized rectangles shared by the CPU and procedural GPU feasibility paths.</summary>
public static class Workload
{
    /// <summary>Bounds in normalized [0,1] viewport units, not engineering world coordinates.</summary>
    public readonly record struct Bounds(double X, double Y, double Width, double Height);
    /// <summary>Returns the deterministic rectangle for an instance index.</summary>
    public static Bounds At(int index) { ArgumentOutOfRangeException.ThrowIfNegative(index); ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, 16384); return new((index % 128) / 128.0, (index / 128) / 128.0, 1.0 / 128, 1.0 / 512); }
    /// <summary>Validates bounded experiment dimensions and work, before native allocation.</summary>
    public static void Validate(int width, int height, int count) { ArgumentOutOfRangeException.ThrowIfLessThan(width, 1); ArgumentOutOfRangeException.ThrowIfGreaterThan(width, 16384); ArgumentOutOfRangeException.ThrowIfLessThan(height, 1); ArgumentOutOfRangeException.ThrowIfGreaterThan(height, 16384); ArgumentOutOfRangeException.ThrowIfLessThan(count, 1); ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 16384); }
}