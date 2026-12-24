using System.Runtime.InteropServices;
namespace ViewportForge.Experiments;
/// <summary>Deterministic permuted, variable-size rectangles in normalized viewport coordinates.</summary>
public static class IrregularWorkload
{
    /// <summary>Four binary-exact relative f32 values; 16-byte GPU instance stride.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Instance(float X, float Y, float Width, float Height);
    /// <summary>Creates an instance inside a unique 8x4 reference-pixel cell at 1024x512.</summary>
    public static Instance At(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, 16384);
        var cell = (index * 8191 + 37) & 16383;
        var x = (cell % 128) * 8 + ((index >> 3) & 1);
        var y = (cell / 128) * 4 + ((index >> 4) & 1);
        return new(x / 1024f, y / 512f, (1 + index * 5 % 6) / 1024f, (1 + index / 7 % 2) / 512f);
    }
    /// <summary>Independent integer inverse pixel oracle; does not inspect generated instance data.</summary>
    public static bool IsFilled(int x, int y, int count)
    {
        if (x < 0 || x >= 1024 || y < 0 || y >= 512) return false;
        // 8191 is its own multiplicative inverse modulo 16384.
        var index = (((y / 4 * 128 + x / 8) - 37) * 8191) & 16383;
        if (index >= count) return false;
        var localX = x % 8 - ((index / 8) % 2);
        var localY = y % 4 - ((index / 16) % 2);
        return localX >= 0 && localX < 1 + index * 5 % 6 && localY >= 0 && localY < 1 + index / 7 % 2;
    }
}
