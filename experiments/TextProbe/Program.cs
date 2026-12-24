using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using TextProbe;

TextInput.AssertContract();
if(args.Contains("--input-tests"))return 0;
ProofApplication.Smoke=args.Contains("--smoke");
return AppBuilder.Configure<ProofApplication>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);

/// <summary>Uses the same native desktop initialization as InteractiveGallery for the bounded text proof.</summary>
public sealed class ProofApplication : Application
{
    /// <summary>Closes the native window after assertions when requested.</summary>
    public static bool Smoke { get; set; }
    /// <inheritdoc/>
    public override void Initialize()=>Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
    /// <inheritdoc/>
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window=new Window { Title="ViewportForge text reuse experiment",Width=720,Height=220,Content=new TextBlock { Margin=new Thickness(20),Text="Text shaping and native raster extraction feasibility\nForce = -12.345 kN; é; السَّلَامُ عَلَيْكُمْ\nInstalled platform fonts — not a production atlas" } };
            desktop.MainWindow=window;
            window.Opened+=(_,_)=>Dispatcher.UIThread.Post(()=>
            {
                try { RasterProof.Run();if(Smoke)desktop.Shutdown(0); }
                catch(Exception failure) { Console.Error.WriteLine(failure);desktop.Shutdown(1); }
            });
        }
        base.OnFrameworkInitializationCompleted();
    }
}
