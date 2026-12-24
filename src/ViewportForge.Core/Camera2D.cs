namespace ViewportForge.Core;

/// <summary>A double-precision point, interpreted in world or physical-pixel units by the operation.</summary>
public readonly record struct WorldPoint(double X, double Y);

/// <summary>Maps world coordinates to physical framebuffer pixels, with positive Y downward.</summary>
public readonly record struct Camera2D
{
    /// <summary>World point mapped to pixel (0,0).</summary>
    public WorldPoint Origin { get; }
    /// <summary>Positive physical pixels per world unit.</summary>
    public double Scale { get; }
    /// <summary>Creates a finite camera; coordinates retain the representability limits of doubles.</summary>
    public Camera2D(WorldPoint origin, double scale) { Validate(origin); if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale)); Origin = origin; Scale = scale; }
    /// <summary>Subtracts the world origin before scaling, preserving local detail near large origins.</summary>
    public WorldPoint Project(WorldPoint world) { Validate(world); EnsureInitialized(); return Checked(new((world.X-Origin.X)*Scale,(world.Y-Origin.Y)*Scale)); }
    /// <summary>Returns the world point under a physical pixel.</summary>
    public WorldPoint Unproject(WorldPoint pixel) { Validate(pixel); EnsureInitialized(); return Checked(new(Origin.X+pixel.X/Scale,Origin.Y+pixel.Y/Scale)); }
    /// <summary>Moves world content by the given physical-pixel displacement.</summary>
    public Camera2D Pan(WorldPoint pixelDelta) { Validate(pixelDelta); EnsureInitialized(); return new(Checked(new(Origin.X-pixelDelta.X/Scale,Origin.Y-pixelDelta.Y/Scale)),Scale); }
    /// <summary>Changes scale while retaining the world point under the supplied physical-pixel anchor.</summary>
    public Camera2D ZoomAt(WorldPoint anchor, double factor) { var world = Unproject(anchor); if (!double.IsFinite(factor) || factor <= 0) throw new ArgumentOutOfRangeException(nameof(factor)); var scale = Scale*factor; return new(Checked(new(world.X-anchor.X/scale,world.Y-anchor.Y/scale)), scale); }
    /// <summary>Subtracts timestamps exactly in Int128 before converting the difference to double.</summary>
    public static double TimestampDifference(long timestamp, long origin) => (double)((Int128)timestamp-origin);
    private void EnsureInitialized() { if (Scale <= 0) throw new InvalidOperationException("The default camera is not initialized."); }
    private static void Validate(WorldPoint p) { if (!double.IsFinite(p.X) || !double.IsFinite(p.Y)) throw new ArgumentOutOfRangeException(nameof(p)); }
    private static WorldPoint Checked(WorldPoint p) { Validate(p); return p; }
}
