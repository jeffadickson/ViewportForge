using System.Numerics;
using System.Runtime.InteropServices;
using ViewportForge.Core;
namespace ViewportForge.Text;

/// <summary>An unmanaged physical-pixel glyph instance; cell identity is validated against the supplied snapshot.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 64)]
public readonly struct GlyphQuad
{
    /// <summary>Integer physical x,y,width,height.</summary>
    public readonly Vector4 Geometry;
    /// <summary>Half-open physical clip rectangle.</summary>
    public readonly Vector4 Clip;
    /// <summary>Straight numeric RGBA.</summary>
    public readonly Vector4 Color;
    /// <summary>Integer atlas cell index and three reserved zeros.</summary>
    public readonly Vector4 Parameters;
    /// <summary>Creates a raw wire record; consumers validate before uploading.</summary>
    public GlyphQuad(Vector4 geometry, Vector4 clip, Vector4 color, Vector4 parameters)
        => (Geometry, Clip, Color, Parameters) = (geometry, clip, color, parameters);
    /// <summary>Creates a quad whose dimensions match the supplied entry.</summary>
    public static GlyphQuad Create(GlyphEntry entry, float x, float y, Vector4 color, Vector4 clip)
        => new(new(x, y, entry.Width, entry.Height), clip, color, new(entry.Index, 0, 0, 0));
    /// <summary>Checks bounded physical fields, integer placement, cell index and reserved parameters.</summary>
    public bool IsValid => new Primitive(Geometry, Clip, Color, default).IsValid &&
        Geometry.X == MathF.Truncate(Geometry.X) && Geometry.Y == MathF.Truncate(Geometry.Y) &&
        Geometry.Z == MathF.Truncate(Geometry.Z) && Geometry.W == MathF.Truncate(Geometry.W) &&
        Geometry.Z <= 62 && Geometry.W <= 62 && Parameters.X >= 0 && Parameters.X < 256 &&
        Parameters.X == MathF.Truncate(Parameters.X) && Parameters.Y == 0 && Parameters.Z == 0 && Parameters.W == 0;
}
