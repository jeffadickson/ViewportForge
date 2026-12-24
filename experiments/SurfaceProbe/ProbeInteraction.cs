namespace ViewportForge.Experiments;

/// <summary>Typed experiment command shared by the Avalonia and HWND input adapters.</summary>
public readonly record struct AdjustVisibleCount(int WheelDirection);

/// <summary>Bounded command state; zero direction is a no-op and failed commands preserve state.</summary>
public sealed class ProbeInteraction
{
    /// <summary>Stable command identifier used by both input adapters.</summary>
    public const string CommandId = "viewportforge.probe.adjust-visible-count";
    /// <summary>Current number of visible instances.</summary>
    public int Count { get; private set; }
    /// <summary>Number of successful commands, including bounded no-ops.</summary>
    public int Commands { get; private set; }
    /// <summary>Creates state with a validated initial instance count.</summary>
    public ProbeInteraction(int count) { Workload.Validate(1, 1, count); Count = count; }
    /// <summary>Applies one wheel direction, independent of platform delta units.</summary>
    public int Execute(AdjustVisibleCount command)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(command.WheelDirection, -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(command.WheelDirection, 1);
        Count = Math.Clamp(Count + command.WheelDirection * 128, 1, 16384);
        Commands++;
        return Count;
    }
}
