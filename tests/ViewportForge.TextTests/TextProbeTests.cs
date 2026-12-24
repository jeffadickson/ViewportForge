using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CsCheck;
using TextProbe;
using Xunit;

namespace ViewportForge.Tests;

public sealed class TextProbeTests
{
    [Fact]
    public void BoundedMalformedInputPreservesAcceptedValue()
    {
        Assert.Equal(string.Empty, new TextInput().Value);
        TextInput.AssertContract();
    }

    [Fact]
    public void SurrogatePairsMatchIndependentUtf16Oracle() => Gen.Int.Sample(bits =>
    {
        char first = (char)bits, second = (char)(bits >> 16);
        var text = new string([first, second]);
        bool valid = !char.IsSurrogate(first) && !char.IsSurrogate(second)
            || char.IsHighSurrogate(first) && char.IsLowSurrogate(second);
        var input = new TextInput(); input.TrySet("accepted");
        Assert.Equal(valid, input.TrySet(text));
        Assert.Equal(valid ? text : "accepted", input.Value);
    }, seed: "5646120403101", iter: 10000);

    [TextDesktopFact, Trait("Category", "Desktop")]
    public void NativeShapingAndRasterMatchHost()
    {
        Exception? failure = null; int? exit = null;
        var thread = new Thread(() =>
        {
            try
            {
                exit = AppBuilder.Configure<TextTestApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
            }
            catch (Exception exception) { failure = exception; }
        })
        { IsBackground = true };
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Desktop text proof exceeded timeout");
        Assert.Null(failure); Assert.Null(TextTestApplication.NativeFailure); Assert.Equal(0, exit);
    }
}

/// <summary>One native dispatcher per test process; all native assertions execute on its UI owner.</summary>
public sealed class TextTestApplication : Application
{
    public static Exception? NativeFailure { get; private set; }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new Window { Width = 320, Height = 120, Title = "ViewportForge native text tests" };
            desktop.MainWindow = window;
            window.Opened += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    RasterProof.Run();
                    GlyphAdapterTests.RunNativeAssertions(); MultiLabelTests.RunNativeAssertions();
                    desktop.Shutdown(0);
                }
                catch (Exception failure)
                {
                    NativeFailure = failure;
                    Console.Error.WriteLine(failure);
                    desktop.Shutdown(1);
                }
            });
        }
        base.OnFrameworkInitializationCompleted();
    }
}

/// <summary>Desktop-native qualification is opt-in; it is not physical-GPU qualification.</summary>
public sealed class TextDesktopFactAttribute : FactAttribute
{
    public TextDesktopFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("VIEWPORTFORGE_DESKTOP_TESTS") != "1")
            Skip = "Requires VIEWPORTFORGE_DESKTOP_TESTS=1 and a native desktop";
    }
}
