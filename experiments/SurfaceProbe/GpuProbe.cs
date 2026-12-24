using WebGpuSharp;
using WebGpuSharp.FFI;
using WebGpuSharp.Marshalling;
namespace ViewportForge.Experiments;

/// <summary>Native WebGPU spike; cleanup destroys target storage but wrapper release remains finalizer-driven.</summary>
internal sealed class GpuProbe : IDisposable
{
    private readonly Instance instance;
    private readonly Adapter adapter;
    private readonly Device device;
    private readonly Queue queue;
    private readonly RenderPipeline pipeline;
    private Surface? surface;
    private Texture? target;
    private int width, height;
    private readonly int count;
    internal GpuProbe(int width, int height, int count, nint hwnd = 0, bool requireHardware = false)
    {
        Workload.Validate(width, height, count);
        this.count = count;
        instance = WebGPU.CreateInstance() ?? throw new InvalidOperationException("No WebGPU instance");
        if (hwnd != 0) CreateSurface(hwnd);
        adapter = instance.RequestAdapterSync(new() { CompatibleSurface = surface! }, 10_000_000_000);
        var info = adapter.GetInfo();
        Console.WriteLine($"Adapter: {info.Description}; device={info.Device}; backend={info.BackendType}; type={info.AdapterType}");
        if (requireHardware && info.AdapterType is not AdapterType.IntegratedGPU and not AdapterType.DiscreteGPU) throw new InvalidOperationException("Physical GPU required for this qualification check");
        device = adapter.RequestDeviceSync(10_000_000_000); queue = device.GetQueue();
        device.PushErrorScope(ErrorFilter.Validation);
        var shader = device.CreateShaderModuleWGSL(new() { Code = Shader });
        pipeline = device.CreateRenderPipelineSync(new()
        {
            Layout = null,
            Vertex = new() { Module = shader, EntryPoint = "vs" },
            Fragment = new() { Module = shader, EntryPoint = "fs", Targets = [new() { Format = TextureFormat.BGRA8Unorm }] },
            Primitive = new() { Topology = PrimitiveTopology.TriangleList }
        });
        Resize(width, height);
        CheckValidation();
        device.PushErrorScope(ErrorFilter.Validation);
    }
    private unsafe void CreateSurface(nint hwnd)
    {
        var windows = new SurfaceSourceWindowsHWNDFFI
        {
            Chain = new() { SType = SType.SurfaceSourceWindowsHWND },
            Hwnd = (void*)hwnd,
            Hinstance = (void*)NativeWindow.GetModuleHandle(null)
        };
        surface = instance.CreateSurface(new SurfaceDescriptor(ref windows));
    }
    internal void Resize(int w, int h)
    {
        Workload.Validate(w, h, count); queue.OnSubmittedWorkSync(10_000_000_000);
        target?.Destroy(); target = null;
        width = w; height = h;
        if (surface is not null) surface.Configure(new() { Device = device, Width = (uint)w, Height = (uint)h, Format = TextureFormat.BGRA8Unorm, Usage = TextureUsage.RenderAttachment, PresentMode = PresentMode.Fifo, AlphaMode = CompositeAlphaMode.Auto });
        else target = device.CreateTexture(new() { Size = new((uint)w, (uint)h, 1), Format = TextureFormat.BGRA8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySrc, Dimension = TextureDimension.D2 });
    }
    internal void Render(bool wait)
    {
        // Transient managed wrappers are intentionally measured, not claimed allocation-free.
        var acquired = surface?.GetCurrentTexture();
        if (acquired is { } a && a.Status is not SurfaceGetCurrentTextureStatus.SuccessOptimal and not SurfaceGetCurrentTextureStatus.SuccessSuboptimal) throw new InvalidOperationException($"Surface acquisition failed: {a.Status}; recovery is not implemented in this spike");
        var frameTexture = acquired?.Texture;
        var view = (frameTexture ?? target ?? throw new InvalidOperationException("No target")).CreateView();
        var encoder = device.CreateCommandEncoder();
        var pass = encoder.BeginRenderPass(new() { ColorAttachments = [new() { View = view, LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = new(0.02, 0.03, 0.04, 1) }] });
        pass.SetPipeline(pipeline); pass.Draw(6, (uint)count); pass.End();
        var command = encoder.Finish(); queue.Submit(command);
        if (surface is not null) surface.Present();
        if (wait) queue.OnSubmittedWorkSync(10_000_000_000);
    }
    // Test-only readback. Normal rendering never transfers framebuffer pixels to the CPU.
    internal void VerifyPartialRaster()
    {
        if (surface is not null || width != 1024 || height != 512 || count != 129)
            throw new InvalidOperationException("Reference check requires offscreen 1024x512 and 129 instances");
        const uint stride = 4096; const uint bytes = stride * 512;
        var readback = device.CreateBuffer(new() { Size = bytes, Usage = BufferUsage.MapRead | BufferUsage.CopyDst });
        try
        {
            var encoder = device.CreateCommandEncoder();
            encoder.CopyTextureToBuffer(new() { Texture = target! }, new() { Buffer = readback, Layout = new() { BytesPerRow = stride, RowsPerImage = 512 } }, new(1024, 512, 1));
            queue.Submit(encoder.Finish()); queue.OnSubmittedWorkSync(10_000_000_000);
            readback.MapSync(MapMode.Read);
            try
            {
                readback.GetConstMappedRange<byte>(0, bytes, data =>
                {
                    if (data.Length != bytes) throw new InvalidOperationException("Incomplete GPU readback");
                    for (var y = 0; y < 512; y++) for (var x = 0; x < 1024; x++)
                    {
                        var filled = y == 0 || (y == 4 && x < 8); var offset = y * (int)stride + x * 4;
                        // BGRA8Unorm linear target; allow one quantization unit, exact coverage.
                        int b = filled ? 153 : 10, g = filled ? 230 : 8, r = filled ? 26 : 5;
                        if (Math.Abs(data[offset] - b) > 1 || Math.Abs(data[offset + 1] - g) > 1 || Math.Abs(data[offset + 2] - r) > 1 || data[offset + 3] != 255)
                            throw new InvalidOperationException($"GPU/reference mismatch at ({x},{y})");
                    }
                });
            }
            finally { readback.Unmap(); }
        }
        finally { readback.Destroy(); }
        Console.WriteLine("GPU/reference raster: 524288 pixels passed; BGRA tolerance=1/255, alpha exact, partial count=129");
    }
    internal void CheckValidation()
    {
        var error = device.PopErrorScopeSync(10_000_000_000);
        if (error.Item1 != ErrorType.NoError) throw new InvalidOperationException($"WebGPU validation: {error}");
    }
    public void Dispose()
    {
        queue.OnSubmittedWorkSync(10_000_000_000); CheckValidation(); surface?.Unconfigure(); target?.Destroy();
        // Managed wrappers release through finalizers: this fails the production lifetime gate.
    }
    // Exact binary fractions match Workload.At; no absolute engineering coordinates enter f32.
    internal const string Shader = """
        @vertex fn vs(@builtin(vertex_index) v:u32,@builtin(instance_index) i:u32)->@builtin(position) vec4f {
          let corners=array<vec2f,6>(vec2f(0,0),vec2f(1,0),vec2f(0,1),vec2f(0,1),vec2f(1,0),vec2f(1,1));
          let origin=vec2f(f32(i%128u)/128.0,f32(i/128u)/128.0);
          let p=origin+corners[v]*vec2f(1.0/128.0,1.0/512.0);
          return vec4f(p.x*2.0-1.0,1.0-p.y*2.0,0,1);
        }
        @fragment fn fs()->@location(0) vec4f { return vec4f(0.1,0.9,0.6,1); }
        """;
}