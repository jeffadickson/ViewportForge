namespace ViewportForge.Rendering;
/// <summary>Identifies the instance stream for one ordered batch.</summary>
public enum RenderBatchKind
{
    /// <summary>Analytic primitives.</summary>
    Primitives,
    /// <summary>Atlas glyph instances.</summary>
    Glyphs
}
/// <summary>One contiguous instance batch. At most 256 ordered batches are accepted per frame.</summary>
public readonly record struct DrawRange(RenderBatchKind Kind, int First, int Count);
