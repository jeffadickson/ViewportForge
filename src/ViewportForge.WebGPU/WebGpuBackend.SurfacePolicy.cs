using WebGpuSharp;

namespace ViewportForge.WebGPU;

public sealed unsafe partial class WebGpuBackend
{
    /// <summary>Selected policy after surface configuration. Mailbox may
    /// replace queued images before the display scans them out.</summary>
    public string SurfacePolicy { get { CheckThread(); return presentationMode.ToString(); } }

    // Only choose advertised modes. Keep the original first-mode fallback
    // for implementations exposing neither FIFO nor the requested Mailbox.
    internal static PresentMode SelectPolicy(ReadOnlySpan<PresentMode> modes,bool preferMailbox)
    {
        if(modes.IsEmpty) throw new ArgumentException("No presentation modes",nameof(modes));
        var fallback=modes[0];
        foreach(var mode in modes)
        {
            if(preferMailbox && mode==PresentMode.Mailbox) return mode;
            if(mode==PresentMode.Fifo) fallback=mode;
        }
        return fallback;
    }
}
