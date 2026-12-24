using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using System.Diagnostics;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace CompositionProbe;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows()) { Console.Error.WriteLine("Windows D3D11 diagnostic only"); return 2; }
        App.Smoke = args.Contains("--smoke"); App.WebGpu = args.Contains("--webgpu"); App.FourK = args.Contains("--4k");
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
        return Environment.ExitCode;
    }
}

/// <summary>Standalone diagnostic app with explicitly selected D3D11 or Dawn WebGPU producer.</summary>
public sealed class App : Application
{
    internal static bool Smoke;
    internal static bool WebGpu;
    internal static bool FourK;
    /// <inheritdoc/>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life)
        {
            var probe = new ProbeControl();
            var grid = new Grid { ClipToBounds = true };
            grid.Children.Add(probe);
            grid.Children.Add(new Border { Background = Brushes.DarkRed, Width = 310, Height = 48, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, Child = new TextBlock { Text = "Avalonia overlay / D3D11 shared texture", Foreground = Brushes.White, Margin = new Thickness(8) } });
            var window = new Window { Title = "CompositionProbe — D3D11 keyed mutex", Width = 800, Height = 560, Content = new Border { Margin = new Thickness(30), ClipToBounds = true, Child = grid } };
            // Defer window closure until all submitted updates have settled.
            bool closing = false;
            window.Closing += async (_, e) => { if (closing) return; e.Cancel = true; closing = true; try { await probe.StopAsync(); await probe.StopAsync(); } catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; } finally { window.Close(); } };
            life.MainWindow = window;
            if (Smoke) window.Opened += async (_, _) => { await Task.Delay(1200); window.Width = 970; window.Height = 650; await Task.Delay(1200); window.Width = 700; await Task.Delay(1200); window.Close(); };
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class ProbeControl : Control
{
    private CompositionDrawingSurface? _surface;
    private CompositionSurfaceVisual? _visual;
    private ICompositionGpuInterop? _interop;
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private SharedImage? _image;
    private Task? _loop;
    private Task? _stopTask;
    private readonly StageSamples _producerSamples = new();
    private readonly StageSamples _consumerSamples = new();
    private bool _stopping;
    private int _frames, _generations;
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _loop = RunAsync();
    }
    private async Task RunAsync()
    {
        try
        {
            var compositor = ElementComposition.GetElementVisual(this)!.Compositor;
            _interop = await compositor.TryGetCompositionGpuInterop().AsTask().WaitAsync(TimeSpan.FromSeconds(5)) ?? throw new InvalidOperationException("No compositor GPU interop");
            var luidBytes = _interop.DeviceLuid ?? throw new InvalidOperationException("No compositor adapter LUID");
            if (luidBytes.Length != 8) throw new InvalidOperationException("Invalid LUID size");
            var luid = BitConverter.ToInt64(luidBytes);
            var requiredHandle = App.WebGpu ? KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureNtHandle : KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureGlobalSharedHandle;
            if (!_interop.SupportedImageHandleTypes.Contains(requiredHandle)) throw new InvalidOperationException($"Missing handle import: {requiredHandle}");
            using var factory = Vortice.DXGI.DXGI.CreateDXGIFactory1<IDXGIFactory4>();
            using var adapter = factory.EnumAdapterByLuid<IDXGIAdapter1>(new Vortice.Luid(unchecked((uint)luid), unchecked((int)(luid >> 32))));
            Vortice.Direct3D11.D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out _device, out _context).CheckError();
            Console.WriteLine($"producer={(App.WebGpu ? "WebGPU-Dawn-D3D11" : "D3D11")} compositorLuid={luid:X16} adapter={adapter.Description1.Description} adapterLuid={adapter.Description1.Luid} format=BGRA8 alpha=opaque origin=top-left cpuReadback=false gpuSnapshotCopy=expected-pinned-Angle");
            _surface = compositor.CreateDrawingSurface();
            _visual = compositor.CreateSurfaceVisual(); _visual.Surface = _surface;
            ElementComposition.SetElementChildVisual(this, _visual);
            while (!_stopping)
            {
                // A fixed 4K producer image exercises copy volume independently of the workstation's display size.
                // The compositor still scales it into the actual control; this is not 4K-display qualification.
                var size = App.FourK ? new PixelSize(3840, 2160) : PixelSize.FromSize(Bounds.Size, TopLevel.GetTopLevel(this)!.RenderScaling);
                if (size.Width > 0 && size.Height > 0)
                {
                    if (_image?.Size != size) { if (_image != null) await _image.DisposeAsync(); _image = null; _image = new SharedImage(_device!, _interop, size, luid, App.WebGpu); _generations++; Console.WriteLine($"generation={_generations} pixels={size} renderScaling={TopLevel.GetTopLevel(this)!.RenderScaling}"); }
                    _visual.Size = new(Bounds.Width, Bounds.Height);
                    var producerStart = Stopwatch.GetTimestamp();
                    _image.Clear(_context!, _frames);
                    _producerSamples.Add(Stopwatch.GetElapsedTime(producerStart).TotalMilliseconds);
                    var clock = Stopwatch.StartNew();
                    // Completion means the consumer snapshot is safe, not physical presentation.
                    await _surface.UpdateWithKeyedMutexAsync(_image.Imported, App.WebGpu ? 0u : 1u, 0);
                    _consumerSamples.Add(clock.Elapsed.TotalMilliseconds);
                    _frames++;
                    if (_frames == 1) Console.WriteLine($"firstConsumerUpdateCompletionMs={clock.Elapsed.TotalMilliseconds:F3}");
                }
                await Task.Delay(16);
            }
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
    }
    internal Task StopAsync() => _stopTask ??= StopCoreAsync();
    private async Task StopCoreAsync()
    {
        _stopping = true;
        if (_loop != null) await _loop;
        ElementComposition.SetElementChildVisual(this, null);
        _surface?.Dispose(); if (_image != null) { await _image.DisposeAsync(); await _image.DisposeAsync(); } _context?.Dispose(); _device?.Dispose();
        _producerSamples.Report(App.WebGpu ? "producer-WebGPU-queue-completion-and-EndAccess" : "producer-D3D11-submission");
        _consumerSamples.Report("consumer-awaited-snapshot-update-includes-UI-scheduling");
        Console.WriteLine($"stopped frames={_frames} generations={_generations} resourcesReleased=true");
        if (_frames == 0) Environment.ExitCode = 1;
    }
}

/// <summary>One bounded shared allocation. The imported borrower is disposed before its producer resource.</summary>
internal sealed class SharedImage : IAsyncDisposable
{
    internal PixelSize Size { get; }
    internal ICompositionImportedGpuImage Imported { get; }
    private readonly ID3D11Texture2D _texture;
    private readonly IDXGIKeyedMutex _mutex;
    private readonly ID3D11RenderTargetView _view;
    private readonly ViewportForge.Experiments.DawnSharedTextureRenderer? _webGpu;
    private nint _ntHandle;
    private Task? _disposeTask;
    private static bool _wrongLuidTested;
    internal SharedImage(ID3D11Device device, ICompositionGpuInterop interop, PixelSize size, long luid, bool webGpu)
    {
        Size = size;
        _texture = device.CreateTexture2D(new Texture2DDescription { Width = (uint)size.Width, Height = (uint)size.Height, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource, MiscFlags = ResourceOptionFlags.SharedKeyedMutex | (webGpu ? ResourceOptionFlags.SharedNTHandle : 0) });
        try
        {
            _mutex = _texture.QueryInterface<IDXGIKeyedMutex>();
            // A fresh mutex starts at key zero. Wrong-key acquisition must time out without ownership.
            var negative = Acquire(_mutex.NativePointer, 99, 0);
            if (negative != 258) throw new InvalidOperationException($"Wrong-key negative check expected WAIT_TIMEOUT, got {negative}");
            Console.WriteLine("wrongKeyNegative=WAIT_TIMEOUT");
            _view = device.CreateRenderTargetView(_texture);
            using var resource = _texture.QueryInterface<IDXGIResource>();
            if (webGpu)
            {
                using var resource1 = _texture.QueryInterface<IDXGIResource1>();
                _ntHandle = resource1.CreateSharedHandle(null, Vortice.DXGI.SharedResourceFlags.Read | Vortice.DXGI.SharedResourceFlags.Write, null);
                if (App.Smoke && !_wrongLuidTested)
                {
                    var rejected = false;
                    try { using var wrong = new ViewportForge.Experiments.DawnSharedTextureRenderer(_ntHandle, luid ^ 0x1000000000000000L, size.Width, size.Height); }
                    catch (Exception error) when (error is InvalidOperationException or PlatformNotSupportedException) { rejected = true; Console.WriteLine($"wrongLuidNegative=rejected type={error.GetType().Name} message={error.Message}"); }
                    if (!rejected) throw new InvalidOperationException("Bogus adapter LUID unexpectedly accepted");
                    _wrongLuidTested = true;
                }
                _webGpu = new ViewportForge.Experiments.DawnSharedTextureRenderer(_ntHandle, luid, size.Width, size.Height);
            }
            Imported = interop.ImportImage(new PlatformHandle(webGpu ? _ntHandle : resource.SharedHandle, webGpu ? KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureNtHandle : KnownPlatformGraphicsExternalImageHandleTypes.D3D11TextureGlobalSharedHandle), new PlatformGraphicsExternalImageProperties { Width = size.Width, Height = size.Height, Format = PlatformGraphicsExternalImageFormat.B8G8R8A8UNorm });
        }
        catch { _webGpu?.Dispose(); if (_ntHandle != 0) CloseHandle(_ntHandle); _view?.Dispose(); _mutex?.Dispose(); _texture.Dispose(); throw; }
    }
    internal void Clear(ID3D11DeviceContext context, int frame)
    {
        if (_webGpu != null) { _webGpu.Render(); return; }
        var acquired = Acquire(_mutex.NativePointer, 0, 2000);
        // WAIT_TIMEOUT is a positive HRESULT: CheckError alone would accept it.
        if (acquired != 0) throw new InvalidOperationException($"AcquireSync failed or timed out: {acquired}");
        try { context.ClearRenderTargetView(_view, new Color4((frame % 120) / 120f, .25f, .65f, 1)); using var context1 = context.QueryInterface<ID3D11DeviceContext1>(); context1.ClearView(_view, new Color4(.1f, .9f, .2f, 1), new Vortice.RawRect[] { new(0, 0, Size.Width / 2, Size.Height / 2) }); context1.ClearView(_view, new Color4(.95f, .25f, .1f, 1), new Vortice.RawRect[] { new(Size.Width / 2, Size.Height / 2, Size.Width, Size.Height) }); context.Flush(); }
        finally { _mutex.ReleaseSync(1); }
    }
    // Vortice projects AcquireSync as void and loses positive WAIT_TIMEOUT. Preserve HRESULT here.
    private static unsafe int Acquire(nint instance, ulong key, uint timeout) => ((delegate* unmanaged[Stdcall]<nint, ulong, uint, int>)(*(nint**)instance)[8])(instance, key, timeout);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);
    public ValueTask DisposeAsync() => new(_disposeTask ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync() { await Imported.DisposeAsync(); _webGpu?.Dispose(); _view.Dispose(); _mutex.Dispose(); _texture.Dispose(); if (_ntHandle != 0) { CloseHandle(_ntHandle); _ntHandle = 0; } }
}










/// <summary>Bounded first-256 observations including startup; nearest-rank percentiles, milliseconds.</summary>
internal sealed class StageSamples
{
    private readonly double[] _samples = new double[256];
    private int _count;
    private long _total;
    internal void Add(double milliseconds)
    {
        _total++;
        if (_count < _samples.Length) _samples[_count++] = milliseconds;
    }
    internal void Report(string stage)
    {
        if (_count == 0) { Console.WriteLine($"stage={stage} sampleCount=0 total=0"); return; }
        var sorted = _samples.AsSpan(0, _count); sorted.Sort();
        double Rank(double quantile) => _samples[Math.Clamp((int)Math.Ceiling(quantile * _count) - 1, 0, _count - 1)];
        Console.WriteLine($"stage={stage} units=ms sampleCount={_count} total={_total} selection=first256 startupIncluded=true percentile=nearest-rank p50={Rank(.5):F3} p95={Rank(.95):F3} p99={Rank(.99):F3} worst={_samples[_count-1]:F3} presentationMeasured=false");
    }
}
