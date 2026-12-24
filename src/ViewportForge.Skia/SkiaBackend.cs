using System.Numerics;
using SkiaSharp;
using ViewportForge.Core;
using ViewportForge.Rendering;
namespace ViewportForge.Skia;

/// <summary>Persistent native Skia raster baseline using native shape drawing, in physical pixels.</summary>
/// <remarks>Skia antialiasing differs from analytic signed-distance coverage at edges. Interior opaque colors agree;
/// edge coverage may differ by up to one channel's full range. This backend issues one native draw per nonempty shape,
/// not an instanced batch. The constructing thread owns every operation.</remarks>
public sealed class SkiaBackend : IRenderBackend
{
    private readonly int owner=Environment.CurrentManagedThreadId;
    private readonly int capacity;
    private readonly SKPaint paint;
    private SKBitmap? bitmap;
    private SKCanvas? canvas;
    private int width,height;
    private bool disposed;
    private FrameScheduler identity=new(1);
    private ulong submitted,drawCalls;
    /// <summary>Creates a native CPU renderer; zero dimensions suspend rendering.</summary>
    public SkiaBackend(int width,int height,int capacity=8192)
    {
        if(!Dimensions(width,height)||capacity<1)throw new ArgumentOutOfRangeException(nameof(width));
        this.capacity=capacity; paint=new() { IsAntialias=true, BlendMode=SKBlendMode.SrcOver };
        try { Allocate(width,height); } catch { paint.Dispose();throw; }
    }
    /// <summary>Framebuffer width in physical pixels.</summary>
    public int Width { get { Check();return width; } }
    /// <summary>Framebuffer height in physical pixels.</summary>
    public int Height { get { Check();return height; } }
    /// <summary>Borrowed premultiplied RGBA8 native storage. Copy before render, resize or disposal for retained ownership.</summary>
    public unsafe ReadOnlySpan<byte> Pixels { get { Check();ObjectDisposedException.ThrowIf(disposed,this); return bitmap is null?ReadOnlySpan<byte>.Empty:new((void*)bitmap.GetPixels(),checked(width*height*4)); } }
    /// <summary>Synchronous native draw counts; upload bytes are zero. ResourceBytes counts bitmap storage, excluding Skia runtime overhead.</summary>
    public RenderStatistics Statistics { get { Check();return new(submitted,submitted,drawCalls,0,0,(ulong)(bitmap?.ByteCount??0),identity.Generation); } }
    /// <summary>Validates the full input before changing native pixels.</summary>
    public RenderStatus TryRender(ReadOnlySpan<Primitive> primitives,Vector4 clearColor,out FrameTicket ticket)
    {
        Check();ticket=default;if(disposed)return RenderStatus.Disposed;
        if(primitives.Length>capacity||!Primitive.IsValidColor(clearColor))return RenderStatus.InvalidInput;
        foreach(ref readonly var p in primitives)if(!p.IsValid)return RenderStatus.InvalidInput;
        if(canvas is null)return RenderStatus.Suspended;
        canvas.Clear(SkiaCanvasPainter.Color(clearColor));
        drawCalls+=SkiaCanvasPainter.Draw(canvas,paint,primitives);
        canvas.Flush();submitted++;ticket=new(identity.Generation,submitted);return RenderStatus.Success;
    }
    /// <summary>All raster draws finish synchronously.</summary>
    public RenderStatus Poll() { Check();return disposed?RenderStatus.Disposed:RenderStatus.Success; }
    /// <summary>Returns immediately after validating timeout; native CPU draws are synchronous.</summary>
    public RenderStatus WaitIdle(TimeSpan timeout) { Check();if(disposed)return RenderStatus.Disposed;return timeout<TimeSpan.Zero||timeout>TimeSpan.FromMinutes(1)?RenderStatus.InvalidInput:RenderStatus.Success; }
    /// <summary>Replaces native storage only after new storage is allocated successfully.</summary>
    public RenderStatus TryResize(int width,int height) { Check();if(disposed)return RenderStatus.Disposed;if(!Dimensions(width,height))return RenderStatus.InvalidInput;if(width==this.width&&height==this.height)return RenderStatus.Success;Allocate(width,height);return RenderStatus.Success; }
    private void Allocate(int w,int h)
    {
        SKBitmap? next=null;SKCanvas? nextCanvas=null;
        try { if(w!=0&&h!=0) { next=new SKBitmap(new SKImageInfo(w,h,SKColorType.Rgba8888,SKAlphaType.Premul));nextCanvas=new SKCanvas(next); } }
        catch { nextCanvas?.Dispose();next?.Dispose();throw; }
        canvas?.Dispose();bitmap?.Dispose();canvas=nextCanvas;bitmap=next;width=w;height=h;
    }
    private static bool Dimensions(int w,int h)=>w>=0&&h>=0&&w<=8192&&h<=8192;
    private void Check() { if(Environment.CurrentManagedThreadId!=owner)throw new InvalidOperationException("Backend operations require the constructing render thread."); }
    /// <summary>Releases native canvas, paint and bitmap resources; repeated disposal is harmless.</summary>
    public void Dispose() { Check();if(disposed)return;disposed=true;canvas?.Dispose();bitmap?.Dispose();paint.Dispose();canvas=null;bitmap=null; }
}
