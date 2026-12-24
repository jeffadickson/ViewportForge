using ViewportForge.Experiments;
using Xunit;
namespace ViewportForge.Tests;

/// <summary>Real HWND checks are separate from headless CPU and physical-GPU qualification.</summary>
public sealed class DesktopFactAttribute : FactAttribute
{
    public DesktopFactAttribute()
    {
        if (!OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("VIEWPORTFORGE_DESKTOP_TESTS") != "1")
            Skip = "Requires Windows and VIEWPORTFORGE_DESKTOP_TESTS=1";
    }
}
public sealed class NativeWindowTests
{
    [DesktopFact]
    [Trait("Category", "DesktopNative")]
    public void WheelFailureIsLatchedAndRethrownAtManagedBoundary()
    {
        var window = NativeWindow.Create(0, 100, 100);
        try
        {
            var expected = new InvalidOperationException("input regression");
            var calls = 0;
            using (var input = NativeWindow.AttachWheel(window, _ => { calls++; throw expected; }))
            {
                for (var i = 0; i < 2; i++) NativeWindow.SendMessage(window, 0x020A, unchecked((nuint)(uint)(120 << 16)), 0);
                Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => input.ThrowIfFaulted()));
                Assert.Equal(1, calls);
            }
            var count = 0;
            var next = NativeWindow.AttachWheel(window, direction => count += direction);
            NativeWindow.SendMessage(window, 0x020A, unchecked((nuint)(uint)(-120 << 16)), 0);
            Assert.Equal(-1, count); next.Dispose(); next.Dispose();
            using var observed = NativeWindow.AttachWheel(window, _ => { }, (_, _, _) => throw expected);
            NativeWindow.SendMessage(window, 0x0200, 0, 0);
            Assert.Same(expected, Assert.Throws<InvalidOperationException>(() => observed.ThrowIfFaulted()));
        }
        finally { if (NativeWindow.IsWindow(window)) NativeWindow.DestroyWindow(window); }
    }
}
