using System.Numerics;
using System.Runtime.InteropServices;

namespace ViewportForge.Core;

/// <summary>A backend-independent physical-pixel primitive. Colors are straight numeric UNORM RGBA.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 64)]
public readonly struct Primitive
{
    /// <summary>Maximum absolute physical coordinate, extent or stroke width. Adapters must cull/clip larger world geometry before conversion; the 8192 bound qualifies float32 coverage within 2/255 on the tested near-limit differential cases.</summary>
    public const float MaximumPhysicalMagnitude = 8192;
    /// <summary>Bounds (x,y,w,h), or line endpoints (x0,y0,x1,y1).</summary>
    public readonly Vector4 Geometry;
    /// <summary>Half-open physical-pixel clipping rectangle (x,y,w,h); upper bounds use float32 x+w and y+h before comparison.</summary>
    public readonly Vector4 Clip;
    /// <summary>Straight RGBA channels in [0,1].</summary>
    public readonly Vector4 Color;
    /// <summary>Kind (rectangle 0, circle 1, line 2), line width, and two reserved zeros.</summary>
    public readonly Vector4 Parameters;
    /// <summary>Creates a raw record; consumers must validate before submission.</summary>
    public Primitive(Vector4 geometry, Vector4 clip, Vector4 color, Vector4 parameters)
        => (Geometry, Clip, Color, Parameters) = (geometry, clip, color, parameters);
    /// <summary>Whether all fields satisfy the portable rendering contract.</summary>
    public bool IsValid => Bounded(Geometry) && Bounded(Clip) && IsValidColor(Color)
        && Clip.Z >= 0 && Clip.W >= 0 && float.IsFinite(Clip.X + Clip.Z) && float.IsFinite(Clip.Y + Clip.W)
        && Parameters.Z == 0 && Parameters.W == 0
        && (Parameters.X == 2 ? float.IsFinite(Parameters.Y) && Parameters.Y >= 0 && Parameters.Y <= MaximumPhysicalMagnitude
            : (Parameters.X == 0 || Parameters.X == 1) && Parameters.Y == 0 && Geometry.Z >= 0 && Geometry.W >= 0
                && float.IsFinite(Geometry.X + Geometry.Z) && float.IsFinite(Geometry.Y + Geometry.W)
                && (Parameters.X != 1 || Geometry.Z == Geometry.W));
    /// <summary>Tests a straight RGBA value without allocating.</summary>
    public static bool IsValidColor(Vector4 color) => Finite(color) && Vector4.Min(color, Vector4.Zero) == Vector4.Zero && Vector4.Max(color, Vector4.One) == Vector4.One;
    private static bool Finite(Vector4 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && float.IsFinite(v.W);
    private static bool Bounded(Vector4 v) => Finite(v) && Vector4.Max(Vector4.Abs(v), new Vector4(MaximumPhysicalMagnitude)) == new Vector4(MaximumPhysicalMagnitude);
    /// <summary>Creates a rectangle; zero area has empty coverage.</summary>
    public static Primitive Rectangle(float x, float y, float width, float height, Vector4 color, Vector4 clip) => new(new(x, y, width, height), clip, color, default);
    /// <summary>Creates a circle with the specified center and nonnegative radius.</summary>
    public static Primitive Circle(float x, float y, float radius, Vector4 color, Vector4 clip) => new(new(x-radius, y-radius, radius*2, radius*2), clip, color, new(1, 0, 0, 0));
    /// <summary>Creates a round-capped thick line; coincident endpoints form a disk.</summary>
    public static Primitive Line(float x0, float y0, float x1, float y1, float width, Vector4 color, Vector4 clip) => new(new(x0,y0,x1,y1), clip, color, new(2,width,0,0));
}

/// <summary>A bounded, caller-owned batch. Full or invalid additions leave existing contents unchanged.</summary>
public sealed class PrimitiveBatch
{
    private readonly Primitive[] items;
    /// <summary>Creates a batch with an explicit positive maximum number of records.</summary>
    public PrimitiveBatch(int capacity) { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity); items = new Primitive[capacity]; }
    /// <summary>Current number of records.</summary>
    public int Count { get; private set; }
    /// <summary>Maximum number of records.</summary>
    public int Capacity => items.Length;
    /// <summary>Borrowed records valid until the next mutation; submission must copy before returning.</summary>
    public ReadOnlySpan<Primitive> Primitives => items.AsSpan(0, Count);
    /// <summary>Appends a validated record if capacity remains.</summary>
    public bool TryAdd(Primitive primitive) { if (Count == items.Length || !primitive.IsValid) return false; items[Count++] = primitive; return true; }
    /// <summary>Empties the batch without reallocating.</summary>
    public void Clear() => Count = 0;
}
