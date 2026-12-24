using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using WebGpuSharp;
using WebGpuSharp.FFI;
namespace ViewportForge.Experiments;

/// <summary>
/// Sequential raw-handle surface/offscreen trial. Owns creation references directly, with no
/// managed WebGPU wrappers. This is not the production resource manager or surface adapter.
/// </summary>
internal sealed unsafe class RawGpuProbe : IDisposable
{
    private InstanceHandle instance;
    private AdapterHandle adapter;
    private DeviceHandle device;
    private QueueHandle queue;
    private RenderPipelineHandle pipeline;
    private BufferHandle instances;
    private readonly bool uploaded;
    internal ulong UploadBytes { get; private set; }
    internal ulong UpdateUploadBytes { get; private set; }
    private TextureHandle target;
    private TextureViewHandle view;
    private SurfaceHandle surface;
    private nint sharedMemory;
    private bool sharedInitialized;
    private TextureFormat format = TextureFormat.BGRA8Unorm;
    private CompositeAlphaMode alphaMode;
    private PresentMode presentMode;
    private NativeCompletion? completion;
    private int width, height, count;
    private bool disposed, ownsGate, faulted, configured;
    private int errorBaseline, validationBaseline;
    private static int activeProbe, errors, validationErrors, liveReferences;
    internal static int LiveReferences => Volatile.Read(ref liveReferences);
    internal int Acquired { get; private set; }
    internal int Released { get; private set; }

    internal RawGpuProbe(int width, int height, int count, bool requireHardware = false, string? shaderSource = null, nint hwnd = 0, bool uploaded = false, nint xDisplay = 0, nint sharedHandle = 0, long adapterLuid = 0)
    {
        Workload.Validate(width, height, count);
        this.width = width; this.height = height; this.count = count;
        this.uploaded = uploaded;
        // Process-wide native error callbacks are intentionally confined to one raw trial.
        if (Interlocked.CompareExchange(ref activeProbe, 1, 0) != 0) throw new InvalidOperationException("Only one raw probe may be active");
        ownsGate = true; errorBaseline = Volatile.Read(ref errors); validationBaseline = Volatile.Read(ref validationErrors);
        try
        {
            completion = new NativeCompletion();
            var feature = InstanceFeatureName.TimedWaitAny;
            var descriptor = new InstanceDescriptorFFI { RequiredFeatureCount = 1, RequiredFeatures = &feature };
            instance = Own(WebGPU_FFI.CreateInstance(&descriptor));
            if (hwnd != 0)
            {
                if (OperatingSystem.IsLinux() && xDisplay != 0)
                {
                    var xlib = new SurfaceSourceXlibWindowFFI { Chain = new() { SType = SType.SurfaceSourceXlibWindow }, Display = (void*)xDisplay, Window = (ulong)hwnd };
                    var surfaceDescriptor = new SurfaceDescriptorFFI { NextInChain = &xlib.Chain };
                    surface = Own(instance.CreateSurface(&surfaceDescriptor));
                }
                else
                {
                if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Supply an Xlib display for Linux presentation");
                var windows = new SurfaceSourceWindowsHWNDFFI { Chain = new() { SType = SType.SurfaceSourceWindowsHWND }, Hwnd = (void*)hwnd, Hinstance = (void*)NativeWindow.GetModuleHandle(null) };
                var surfaceDescriptor = new SurfaceDescriptorFFI { NextInChain = &windows.Chain };
                surface = Own(instance.CreateSurface(&surfaceDescriptor));
                }
            }
            var luid = new DawnSharedApi.AdapterLuid { Chain = new() { SType = SType.RequestAdapterOptionsLUID }, Luid = adapterLuid };
            var options = new RequestAdapterOptionsFFI { CompatibleSurface = surface };
            if (sharedHandle != 0) { options.NextInChain = &luid.Chain; options.BackendType = BackendType.D3D11; }
            var adapterFuture = instance.RequestAdapter(&options, new() { Mode = CallbackMode.WaitAnyOnly, Callback = &AdapterReady, Userdata1 = completion.Begin(NativeResultKind.Adapter) });
            var status = Wait(adapterFuture, out var result);
            // Transfer even an unsuccessful callback's non-null result before checking status.
            if (result != 0) adapter = Own(new AdapterHandle(result));
            if (status != (int)RequestAdapterStatus.Success || adapter == AdapterHandle.Null) throw new InvalidOperationException($"Adapter request: {status}");
            var info = adapter.GetInfo() ?? throw new InvalidOperationException("No adapter information");
            Console.WriteLine($"Raw adapter: {info.Description}; device={info.Device}; backend={info.BackendType}; type={info.AdapterType}");
            if (requireHardware && info.AdapterType is not AdapterType.IntegratedGPU and not AdapterType.DiscreteGPU) throw new InvalidOperationException("Physical GPU required");
            var deviceDescriptor = new DeviceDescriptorFFI
            {
                UncapturedErrorCallbackInfo = new() { Callback = &UncapturedError },
                DeviceLostCallbackInfo = new() { Mode = CallbackMode.AllowSpontaneous, Callback = &DeviceLost }
            };
            var sharedFeature = DawnSharedApi.SharedDxgi;
            var toggle = "d3d11_disable_fence\0"u8;
            Future deviceFuture;
            fixed (byte* togglePointer = toggle)
            {
                var toggleEntry = togglePointer;
                var toggles = new DawnSharedApi.Toggles { Chain = new() { SType = SType.DawnTogglesDescriptor }, EnabledCount = 1, Enabled = &toggleEntry };
                if (sharedHandle != 0)
                {
                    if (!adapter.HasFeature(sharedFeature)) throw new PlatformNotSupportedException("Dawn shared DXGI texture memory unavailable");
                    deviceDescriptor.NextInChain = &toggles.Chain;
                    deviceDescriptor.RequiredFeatureCount = 1; deviceDescriptor.RequiredFeatures = &sharedFeature;
                }
                deviceFuture = adapter.RequestDevice(&deviceDescriptor, new() { Mode = CallbackMode.WaitAnyOnly, Callback = &DeviceReady, Userdata1 = completion.Begin(NativeResultKind.Device) });
            }
            status = Wait(deviceFuture, out result);
            if (result != 0) device = Own(new DeviceHandle(result));
            if (status != (int)RequestDeviceStatus.Success || device == DeviceHandle.Null) throw new InvalidOperationException($"Device request: {status}");
            queue = Own(device.GetQueue());
            if (sharedHandle != 0)
            {
                var dxgi = new DawnSharedApi.DxgiDescriptor { Chain = new() { SType = SType.SharedTextureMemoryDXGISharedHandleDescriptor }, Handle = sharedHandle, UseKeyedMutex = 1 };
                var sharedDescriptor = new DawnSharedApi.MemoryDescriptor { Next = &dxgi.Chain };
                sharedMemory = DawnSharedApi.Import((nuint)device, &sharedDescriptor);
                if (sharedMemory == 0) throw new InvalidOperationException("No Dawn shared memory handle");
                Acquired++; Interlocked.Increment(ref liveReferences);
                CheckErrors();
            }
            if (surface != SurfaceHandle.Null) NegotiateSurface();
            CreatePipeline(shaderSource ?? (uploaded ? UploadedShader : GpuProbe.Shader));
            if (uploaded) UploadInstances();
            CheckErrors();
            Resize(width, height);
            CheckErrors();
        }
        catch { ReleaseAll(); throw; }
    }
    // Capabilities are native-owned output arrays; always free them, including failed selection.
    private void NegotiateSurface()
    {
        var caps = new SurfaceCapabilitiesFFI();
        try
        {
            if (surface.GetCapabilities(adapter, &caps) != Status.Success || caps.FormatCount == 0 || caps.AlphaModeCount == 0 || caps.PresentModeCount == 0)
                throw new InvalidOperationException("Surface has no compatible configuration");
            if ((caps.Usages & TextureUsage.RenderAttachment) == 0) throw new InvalidOperationException("Surface cannot be a render attachment");
            format = caps.Formats[0]; alphaMode = caps.AlphaModes[0]; presentMode = caps.PresentModes[0];
            for (nuint i = 0; i < caps.FormatCount; i++) if (caps.Formats[i] == TextureFormat.BGRA8Unorm) format = caps.Formats[i];
            for (nuint i = 0; i < caps.PresentModeCount; i++) if (caps.PresentModes[i] == PresentMode.Fifo) presentMode = PresentMode.Fifo;
            for (nuint i = 0; i < caps.AlphaModeCount; i++) if (caps.AlphaModes[i] == CompositeAlphaMode.Opaque) alphaMode = CompositeAlphaMode.Opaque;
            Console.WriteLine($"Raw surface: format={format}; present={presentMode}; alpha={alphaMode}; supported formats={caps.FormatCount}");
        }
        finally { WebGPU_FFI.SurfaceCapabilitiesFreeMembers(caps); }
    }
    internal void SetCount(int value)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Workload.Validate(Math.Max(1, width), Math.Max(1, height), value); count = value; overlayCount = 0;
    }
    internal void Resize(int w, int h)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        // Zero dimensions mean suspended presentation; never configure a zero-sized swapchain.
        ArgumentOutOfRangeException.ThrowIfNegative(w); ArgumentOutOfRangeException.ThrowIfNegative(h);
        Workload.Validate(Math.Max(1, w), Math.Max(1, h), Math.Max(1, count));
        if (faulted) throw new InvalidOperationException("Raw probe is faulted and must be disposed");
        try
        {
            WaitQueue(); Release(ref view); Release(ref target);
            width = w; height = h;
            if (surface != SurfaceHandle.Null)
            {
                if (configured) { surface.Unconfigure(); configured = false; }
                if (w != 0 && h != 0)
                {
                    var config = new SurfaceConfigurationFFI { Device = device, Width = (uint)w, Height = (uint)h, Format = format, Usage = TextureUsage.RenderAttachment, PresentMode = presentMode, AlphaMode = alphaMode };
                    surface.Configure(&config);
                    CheckErrors();
                    configured = true;
                }
            }
            else if (w != 0 && h != 0)
            {
                if (sharedMemory != 0)
                {
                    var texture = new TextureDescriptorFFI { Size = new((uint)w, (uint)h, 1), Format = format, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySrc, Dimension = TextureDimension.D2, MipLevelCount = 1, SampleCount = 1 };
                    target = Own(new TextureHandle(DawnSharedApi.CreateTexture(sharedMemory, &texture)));
                }
                else target = Own(device.CreateTexture(new TextureDescriptor { Size = new((uint)w, (uint)h, 1), Format = format, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySrc, Dimension = TextureDimension.D2 }));
                view = Own(target.CreateView(null));
            }
            CheckErrors();
        }
        catch { faulted = true; throw; }
    }
    // Upload all bounded instances once so count commands can reveal any prefix without CPU transfers.
    private void UploadInstances()
    {
        var data = new IrregularWorkload.Instance[16384];
        for (var i = 0; i < data.Length; i++) data[i] = IrregularWorkload.At(i);
        UploadBytes = (ulong)(data.Length * sizeof(IrregularWorkload.Instance));
        var descriptor = new BufferDescriptorFFI { Size = UploadBytes, Usage = BufferUsage.Vertex | BufferUsage.CopyDst };
        instances = Own(device.CreateBuffer(&descriptor));
        fixed (IrregularWorkload.Instance* pointer = data) queue.WriteBuffer(instances, 0, pointer, (nuint)UploadBytes);
    }
    /// <summary>Updates the bounded persistent buffer after scene changes; validates before publishing count.</summary>
    internal void UpdateInstances(ReadOnlySpan<IrregularWorkload.Instance> data)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Workload.Validate(1, 1, data.Length);
        UpdateInstanceRange(0, data); count = data.Length; overlayCount = 0;
    }
    private int overlayStart, overlayCount;
    /// <summary>Changes a validated range without uploading unrelated waveform or overlay instances.</summary>
    internal void UpdateInstanceRange(int first, ReadOnlySpan<IrregularWorkload.Instance> data)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!uploaded || faulted) throw new InvalidOperationException("A healthy uploaded instance probe is required");
        if (first < 0 || first > 16384 || data.Length > 16384 - first) throw new ArgumentOutOfRangeException(nameof(first));
        foreach (var item in data)
            if (!float.IsFinite(item.X) || !float.IsFinite(item.Y) || !float.IsFinite(item.Width) || !float.IsFinite(item.Height) || item.Width < 0 || item.Height < 0)
                throw new ArgumentException("Relative rectangles must have finite coordinates and nonnegative sizes", nameof(data));
        var bytes = (nuint)(data.Length * sizeof(IrregularWorkload.Instance));
        if (bytes == 0) return;
        fixed (IrregularWorkload.Instance* pointer = data) queue.WriteBuffer(instances, (ulong)(first * sizeof(IrregularWorkload.Instance)), pointer, bytes);
        CheckErrors(); UpdateUploadBytes += bytes;
    }
    /// <summary>Draws two disjoint ranges; unused buffer gaps never become visible geometry.</summary>
    internal void SetInstanceLayers(int dataCount, int start, int overlays)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!uploaded || faulted) throw new InvalidOperationException("A healthy uploaded instance probe is required");
        if (dataCount < 0 || start < dataCount || start > 16384 || overlays < 0 || overlays > 16384 - start)
            throw new ArgumentOutOfRangeException(nameof(dataCount));
        count = dataCount; overlayStart = start; overlayCount = overlays;
    }
    private const string UploadedShader = """
        @vertex fn vs(@builtin(vertex_index) v:u32,@location(0) rectangle:vec4f)->@builtin(position) vec4f {
          let corners=array<vec2f,6>(vec2f(0,0),vec2f(1,0),vec2f(0,1),vec2f(0,1),vec2f(1,0),vec2f(1,1));
          let p=rectangle.xy+corners[v]*rectangle.zw;
          return vec4f(p.x*2.0-1.0,1.0-p.y*2.0,0,1);
        }
        @fragment fn fs()->@location(0) vec4f { return vec4f(0.1,0.9,0.6,1); }
        """;
    private void CreatePipeline(string source)
    {
        var bytes = Encoding.UTF8.GetBytes(source);
        ShaderModuleHandle shader = default;
        try
        {
            fixed (byte* code = bytes)
            fixed (byte* vertex = "vs"u8)
            fixed (byte* fragment = "fs"u8)
            {
                var wgsl = new ShaderSourceWGSLFFI { Chain = new() { SType = SType.ShaderSourceWGSL }, Code = StringViewFFI.CreateExplicitlySized(code, bytes.Length) };
                var shaderDescriptor = new ShaderModuleDescriptorFFI { NextInChain = &wgsl.Chain };
                shader = Own(device.CreateShaderModule(&shaderDescriptor));
                var color = new ColorTargetStateFFI { Format = format };
                var fs = new FragmentStateFFI { Module = shader, EntryPoint = StringViewFFI.CreateExplicitlySized(fragment, 2), TargetCount = 1, Targets = &color };
                var attribute = new VertexAttribute { Format = VertexFormat.Float32x4, Offset = 0, ShaderLocation = 0 };
                var layout = new VertexBufferLayoutFFI { ArrayStride = 16, StepMode = VertexStepMode.Instance, AttributeCount = 1, Attributes = &attribute };
                var descriptor = new RenderPipelineDescriptorFFI
                {
                    Vertex = new() { Module = shader, EntryPoint = StringViewFFI.CreateExplicitlySized(vertex, 2), BufferCount = uploaded ? 1u : 0u, Buffers = uploaded ? &layout : null },
                    Fragment = &fs,
                    Primitive = new() { Topology = PrimitiveTopology.TriangleList }
                };
                pipeline = Own(device.CreateRenderPipeline(&descriptor));
            }
        }
        finally { Release(ref shader); }
    }
    internal bool Render(bool wait = true)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (faulted) throw new InvalidOperationException("Raw probe is faulted and must be disposed");
        if (width == 0 || height == 0) return false;
        CommandEncoderHandle encoder = default; RenderPassEncoderHandle pass = default; CommandBufferHandle command = default;
        TextureHandle frameTexture = default; TextureViewHandle frameView = default;
        var sharedAccess = false;
        try
        {
            if (sharedMemory != 0)
            {
                var beginState = new DawnSharedApi.BeginState { Chain = new() { SType = SType.SharedTextureMemoryD3D11BeginState }, RequiresFence = 0 };
                var begin = new DawnSharedApi.BeginDescriptor { Next = &beginState.Chain, Initialized = sharedInitialized ? 1u : 0u };
                if (DawnSharedApi.Begin(sharedMemory, (nuint)target, &begin) != Status.Success) throw new InvalidOperationException("Dawn shared BeginAccess failed");
                sharedAccess = true;
            }
            if (surface != SurfaceHandle.Null)
            {
                var acquired = new SurfaceTextureFFI(); surface.GetCurrentTexture(&acquired);
                if (acquired.Texture != TextureHandle.Null) frameTexture = Own(acquired.Texture);
                if (acquired.Status == SurfaceGetCurrentTextureStatus.Timeout) return false;
                if (acquired.Status is SurfaceGetCurrentTextureStatus.Outdated or SurfaceGetCurrentTextureStatus.Lost)
                {
                    Release(ref frameTexture); Resize(width, height); return false;
                }
                if (acquired.Status is not SurfaceGetCurrentTextureStatus.SuccessOptimal and not SurfaceGetCurrentTextureStatus.SuccessSuboptimal)
                    throw new InvalidOperationException($"Surface acquisition failed: {acquired.Status}");
                frameView = Own(frameTexture.CreateView(null));
            }
            encoder = Own(device.CreateCommandEncoder(null));
            var attachment = new RenderPassColorAttachmentFFI { View = surface == SurfaceHandle.Null ? view : frameView, LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = new(0.02, 0.03, 0.04, 1) };
            var descriptor = new RenderPassDescriptorFFI { ColorAttachmentCount = 1, ColorAttachments = &attachment };
            pass = Own(encoder.BeginRenderPass(&descriptor));
            pass.SetPipeline(pipeline);
            if (uploaded) pass.SetVertexBuffer(0, instances, 0, UploadBytes);
            if (count != 0) pass.Draw(6, (uint)count, 0, 0);
            if (overlayCount != 0) pass.Draw(6, (uint)overlayCount, 0, (uint)overlayStart);
            pass.End();
            command = Own(encoder.Finish(null)); queue.Submit(command);
            if (surface != SurfaceHandle.Null && surface.Present() != Status.Success) throw new InvalidOperationException("Surface presentation failed");
            if (wait || sharedMemory != 0) WaitQueue();
            CheckErrors();
            return true;
        }
        catch { faulted = true; throw; }
        finally
        {
            // Submit retains native work references; these are application recording references.
            Release(ref command); Release(ref pass); Release(ref encoder); Release(ref frameView); Release(ref frameTexture);
            if (sharedAccess)
            {
                var failedBeforeEnd = faulted;
                var end = new DawnSharedApi.EndState();
                try
                {
                    try
                    {
                        if (DawnSharedApi.End(sharedMemory, (nuint)target, &end) != Status.Success) throw new InvalidOperationException("Dawn shared EndAccess failed");
                        sharedInitialized = end.Initialized != 0;
                        if (end.FenceCount != 0) throw new InvalidOperationException("Unexpected fence on keyed-mutex-only bridge");
                    }
                    finally { DawnSharedApi.FreeEnd(end); }
                    CheckErrors();
                }
                catch (Exception cleanupError) when (failedBeforeEnd)
                {
                    // Preserve the primary rendering/wait fault rather than replacing it with cleanup diagnostics.
                    try { Console.Error.WriteLine($"Shared access cleanup after failure: {cleanupError}"); } catch { }
                }
                catch { faulted = true; throw; }
            }
        }
    }
    internal void VerifyRaster()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (faulted) throw new InvalidOperationException("Raw probe is faulted and must be disposed");
        if (surface != SurfaceHandle.Null || width != 1024 || height != 512) throw new InvalidOperationException("Reference oracle requires offscreen 1024x512");
        const uint bytes = 1024 * 512 * 4;
        BufferHandle readback = default; CommandEncoderHandle encoder = default; CommandBufferHandle command = default;
        try
        {
            var bufferDescriptor = new BufferDescriptorFFI { Size = bytes, Usage = BufferUsage.CopyDst | BufferUsage.MapRead };
            readback = Own(device.CreateBuffer(&bufferDescriptor));
            encoder = Own(device.CreateCommandEncoder(null));
            var from = new TexelCopyTextureInfoFFI { Texture = target };
            var to = new TexelCopyBufferInfoFFI { Buffer = readback, Layout = new() { BytesPerRow = 4096, RowsPerImage = 512 } };
            var size = new Extent3D(1024, 512, 1);
            encoder.CopyTextureToBuffer(&from, &to, &size);
            command = Own(encoder.Finish(null)); queue.Submit(command); WaitQueue();
            var future = readback.MapAsync(MapMode.Read, 0, bytes, new() { Mode = CallbackMode.WaitAnyOnly, Callback = &Mapped, Userdata1 = completion!.Begin() });
            if (Wait(future, out _) != (int)MapAsyncStatus.Success) throw new InvalidOperationException("Raw readback mapping failed");
            try
            {
                var pointer = readback.GetConstMappedRange(0, bytes);
                if (pointer is null) throw new InvalidOperationException("Null mapped pixels");
                var pixels = new ReadOnlySpan<byte>(pointer, (int)bytes);
                for (var y = 0; y < 512; y++) for (var x = 0; x < 1024; x++)
                {
                    // Independent inverse pixel oracle: each 8-pixel run is one instance,
                    // and only the first row in a four-row stripe is covered.
                    var filled = uploaded ? IrregularWorkload.IsFilled(x, y, count) : y % 4 == 0 && (y / 4 * 128 + x / 8) < count;
                    var offset = (y * 1024 + x) * 4;
                    int b = filled ? 153 : 10, g = filled ? 230 : 8, r = filled ? 26 : 5;
                    if (Math.Abs(pixels[offset] - b) > 1 || Math.Abs(pixels[offset + 1] - g) > 1 || Math.Abs(pixels[offset + 2] - r) > 1 || pixels[offset + 3] != 255)
                        throw new InvalidOperationException($"Raw raster mismatch at {x},{y}; count={count}");
                }
            }
            finally { readback.Unmap(); }
            CheckErrors();
            Console.WriteLine($"Raw reference passed: 524288 pixels, instances={count}, BGRA tolerance=1/255, alpha exact");
        }
        catch { faulted = true; throw; }
        finally { Release(ref command); Release(ref encoder); Release(ref readback); }
    }
    /// <summary>Exercises actual non-null adapter/device callback results without taking ownership.</summary>
    internal void VerifyAbandonedResults()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var baseline = NativeCompletion.LiveStates;
        foreach (var kind in new[] { NativeResultKind.Adapter, NativeResultKind.Device })
            foreach (var disposeBeforeCallback in new[] { false, true })
            {
                var released = NativeCompletion.ReleasedUnconsumedHandles;
                using var abandoned = new NativeCompletion();
                Future future;
                if (kind == NativeResultKind.Adapter)
                {
                    var options = new RequestAdapterOptionsFFI();
                    future = instance.RequestAdapter(&options, new() { Mode = CallbackMode.WaitAnyOnly, Callback = &AdapterReady, Userdata1 = abandoned.Begin(kind) });
                }
                else
                {
                    var descriptor = new DeviceDescriptorFFI { UncapturedErrorCallbackInfo = new() { Callback = &UncapturedError }, DeviceLostCallbackInfo = new() { Mode = CallbackMode.AllowSpontaneous, Callback = &DeviceLost } };
                    // This instance does not enable MultipleDevicesPerAdapter. Request a fresh adapter
                    // for each abandoned device result rather than reusing the probe's adapter.
                    var options = new RequestAdapterOptionsFFI();
                    var adapterFuture = instance.RequestAdapter(&options, new() { Mode = CallbackMode.WaitAnyOnly, Callback = &AdapterReady, Userdata1 = completion!.Begin(NativeResultKind.Adapter) });
                    var adapterStatus = Wait(adapterFuture, out var adapterResult);
                    AdapterHandle temporary = default;
                    try
                    {
                        if (adapterResult != 0) temporary = Own(new AdapterHandle(adapterResult));
                        if (adapterStatus != (int)RequestAdapterStatus.Success || temporary == AdapterHandle.Null) throw new InvalidOperationException("Abandoned-device adapter request failed");
                        future = temporary.RequestDevice(&descriptor, new() { Mode = CallbackMode.WaitAnyOnly, Callback = &DeviceReady, Userdata1 = abandoned.Begin(kind) });
                    }
                    finally { Release(ref temporary); }
                }
                if (disposeBeforeCallback) abandoned.Dispose();
                var info = new FutureWaitInfo { Future = future };
                if (instance.WaitAny(1, &info, 10_000_000_000) != WaitStatus.Success || !info.Completed) throw new TimeoutException("Abandoned-result callback failed to complete");
                if (!disposeBeforeCallback && !abandoned.HasUnconsumedResult) throw new InvalidOperationException("No non-null abandoned native result");
                abandoned.Dispose();
                if (NativeCompletion.ReleasedUnconsumedHandles != released + 1 || NativeCompletion.LiveStates != baseline) throw new InvalidOperationException("Abandoned native result cleanup mismatch");
                Console.WriteLine($"Abandoned {kind} released; owner disposed before callback={disposeBeforeCallback}");
            }
    }
    /// <summary>Leaves an actual WaitAnyOnly queue callback pending during owner shutdown.</summary>
    internal void VerifyPendingShutdown()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        _ = queue.OnSubmittedWorkDone(new() { Mode = CallbackMode.WaitAnyOnly, Callback = &QueueReady, Userdata1 = completion!.Begin() });
        Dispose();
    }
    private int Wait(Future future, out nuint result)
    {
        var info = new FutureWaitInfo { Future = future };
        var status = instance.WaitAny(1, &info, 10_000_000_000);
        if (status != WaitStatus.Success || !info.Completed) throw new TimeoutException($"Native wait did not complete: {status}");
        return completion!.Take(out result);
    }
    private void WaitQueue()
    {
        var future = queue.OnSubmittedWorkDone(new() { Mode = CallbackMode.WaitAnyOnly, Callback = &QueueReady, Userdata1 = completion!.Begin() });
        if (Wait(future, out _) != (int)QueueWorkDoneStatus.Success) throw new InvalidOperationException("Queue completion failed");
    }
    private void CheckErrors()
    {
        if (Volatile.Read(ref validationErrors) != validationBaseline) throw new RawGpuValidationException("Raw WebGPU validation failed; see native diagnostics");
        if (Volatile.Read(ref errors) != errorBaseline) throw new InvalidOperationException("Raw WebGPU reported a device error; see native diagnostics");
    }
    private T Own<T>(T handle) where T : unmanaged, IWebGpuHandle<T>, IEquatable<T>
    {
        if (T.IsNull(handle)) throw new InvalidOperationException($"Null {typeof(T).Name}");
        Acquired++; Interlocked.Increment(ref liveReferences); return handle;
    }
    private void Release<T>(ref T handle) where T : unmanaged, IWebGpuHandle<T>, IEquatable<T>
    {
        if (T.IsNull(handle)) return;
        var owned = handle; handle = T.Null; T.Release(owned);
        Released++; Interlocked.Decrement(ref liveReferences);
    }
    public void Dispose()
    {
        if (disposed) return;
        try { if (!faulted && completion?.HasPending == false && queue != QueueHandle.Null) WaitQueue(); }
        finally { ReleaseAll(); }
    }
    private void ReleaseAll()
    {
        if (disposed) return;
        disposed = true;
        if (configured) { surface.Unconfigure(); configured = false; }
        // Release methods hand references to the native runtime, which retains submitted work.
        Release(ref view); Release(ref target); Release(ref instances); Release(ref pipeline); Release(ref queue);
        if (sharedMemory != 0) { DawnSharedApi.Release(sharedMemory); sharedMemory = 0; Released++; Interlocked.Decrement(ref liveReferences); }
        Release(ref surface); Release(ref device); Release(ref adapter); Release(ref instance);
        completion?.Dispose(); completion = null;
        if (ownsGate) { ownsGate = false; Volatile.Write(ref activeProbe, 0); }
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void AdapterReady(RequestAdapterStatus status, AdapterHandle value, StringViewFFI message, void* state, void* unused) => NativeCompletion.Complete(state, (int)status, (nuint)value);
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void DeviceReady(RequestDeviceStatus status, DeviceHandle value, StringViewFFI message, void* state, void* unused) => NativeCompletion.Complete(state, (int)status, (nuint)value);
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void QueueReady(QueueWorkDoneStatus status, StringViewFFI message, void* state, void* unused) => NativeCompletion.Complete(state, (int)status);
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Mapped(MapAsyncStatus status, StringViewFFI message, void* state, void* unused) => NativeCompletion.Complete(state, (int)status);
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void UncapturedError(DeviceHandle* device, ErrorType type, StringViewFFI message, void* first, void* second)
    {
        Interlocked.Increment(ref errors);
        if (type == ErrorType.Validation) Interlocked.Increment(ref validationErrors);
        try { Console.Error.WriteLine($"Raw native error {type}: {Encoding.UTF8.GetString(message.AsSpan())}"); } catch { /* Native callbacks cannot propagate managed logging failures. */ }
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void DeviceLost(DeviceHandle* device, DeviceLostReason reason, StringViewFFI message, void* first, void* second)
    {
        // Expected terminal notifications do not describe a rendering failure.
        if (reason is DeviceLostReason.Destroyed or DeviceLostReason.CallbackCancelled) return;
        Interlocked.Increment(ref errors);
    }
}
