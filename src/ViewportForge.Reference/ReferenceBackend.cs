using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Rendering;
namespace ViewportForge.Reference;

/// <summary>Deterministic signed-distance CPU renderer in physical pixels and numeric UNORM space.</summary>
/// <remarks>All operations belong to the constructing thread. Pixel storage is premultiplied RGBA8.</remarks>
public sealed class ReferenceBackend : IRenderBackend
{
    private readonly int owner = Environment.CurrentManagedThreadId;
    private readonly int capacity;
    private byte[] pixels = [];
    private FrameScheduler identity = new(1);
    private bool disposed;
    private int width, height;
    private ulong submitted, drawCalls;
    /// <summary>Creates a bounded CPU renderer; dimensions may be zero to suspend rendering.</summary>
    public ReferenceBackend(int width,int height,int capacity=8192)
    {
        if (!Dimensions(width,height) || capacity<1) throw new ArgumentOutOfRangeException(nameof(width));
        this.capacity=capacity; Allocate(width,height);
    }
    /// <summary>Framebuffer width in physical pixels.</summary>
    public int Width { get { Check(); return width; } }
    /// <summary>Framebuffer height in physical pixels.</summary>
    public int Height { get { Check(); return height; } }
    /// <summary>Borrowed premultiplied RGBA8 bytes, valid until render, resize or disposal. Copy for retained ownership.</summary>
    public ReadOnlySpan<byte> Pixels { get { Check(); ObjectDisposedException.ThrowIf(disposed,this); return pixels; } }
    /// <summary>Synchronous statistics; DrawCalls counts primitive raster dispatches, including empty shapes. ResourceBytes counts pixel array payload only.</summary>
    public RenderStatistics Statistics { get { Check(); return new(submitted,submitted,drawCalls,0,0,(ulong)pixels.Length,identity.Generation); } }
    /// <summary>Validates the entire batch before atomically replacing the image.</summary>
    public RenderStatus TryRender(ReadOnlySpan<Primitive> primitives,Vector4 clearColor,out FrameTicket ticket)
    {
        Check(); ticket=default;
        if(disposed) return RenderStatus.Disposed;
        if(primitives.Length>capacity || !Primitive.IsValidColor(clearColor)) return RenderStatus.InvalidInput;
        foreach(ref readonly var p in primitives) if(!p.IsValid) return RenderStatus.InvalidInput;
        if(width==0 || height==0) return RenderStatus.Suspended;
        for(int n=0;n<pixels.Length;n+=4) { pixels[n]=Byte(clearColor.X*clearColor.W);pixels[n+1]=Byte(clearColor.Y*clearColor.W);pixels[n+2]=Byte(clearColor.Z*clearColor.W);pixels[n+3]=Byte(clearColor.W); }
        foreach(ref readonly var p in primitives) Raster(p);
        submitted++; drawCalls+=(ulong)primitives.Length; ticket=new(identity.Generation,submitted); return RenderStatus.Success;
    }
    private static byte Byte(float x)=>(byte)Math.Clamp((int)MathF.Floor(x*255+.5f),0,255);
    private void Raster(in Primitive p)
    {
        var g=p.Geometry; var c=p.Clip; int kind=(int)p.Parameters.X;
        if(c.Z==0||c.W==0 || (kind!=2&&(g.Z==0||g.W==0)) || (kind==2&&p.Parameters.Y==0)) return;
        // Bounds expand by half a pixel for the analytic AA fringe. Double avoids overflow on legal float inputs.
        double r=kind==2?p.Parameters.Y/2d:0;
        double left=kind==2?Math.Min(g.X,g.Z)-r:g.X, top=kind==2?Math.Min(g.Y,g.W)-r:g.Y;
        double right=kind==2?Math.Max(g.X,g.Z)+r:(double)g.X+g.Z, bottom=kind==2?Math.Max(g.Y,g.W)+r:(double)g.Y+g.W;
        int x0=(int)Math.Clamp(Math.Floor(Math.Max(left-.5,c.X)),0,width), y0=(int)Math.Clamp(Math.Floor(Math.Max(top-.5,c.Y)),0,height);
        int x1=(int)Math.Clamp(Math.Ceiling(Math.Min(right+.5,(double)(c.X+c.Z))),0,width), y1=(int)Math.Clamp(Math.Ceiling(Math.Min(bottom+.5,(double)(c.Y+c.W))),0,height);
        for(int y=y0;y<y1;y++) for(int x=x0;x<x1;x++)
        {
            double px=x+.5,py=y+.5;
            if(px<c.X||py<c.Y||px>=(double)(c.X+c.Z)||py>=(double)(c.Y+c.W)) continue;
            double distance;
            if(kind==0)
            {
                double qx=Math.Abs(px-((double)g.X+g.Z/2d))-g.Z/2d,qy=Math.Abs(py-((double)g.Y+g.W/2d))-g.W/2d;
                distance=Math.Sqrt(Math.Max(qx,0)*Math.Max(qx,0)+Math.Max(qy,0)*Math.Max(qy,0))+Math.Min(Math.Max(qx,qy),0);
            }
            else if(kind==1) { double dx=px-((double)g.X+g.Z/2d),dy=py-((double)g.Y+g.W/2d); distance=Math.Sqrt(dx*dx+dy*dy)-g.Z/2d; }
            else
            {
                double dx=(double)g.Z-g.X,dy=(double)g.W-g.Y,len=dx*dx+dy*dy;
                double t=len==0?0:Math.Clamp(((px-g.X)*dx+(py-g.Y)*dy)/len,0,1);
                double ax=px-g.X-t*dx,ay=py-g.Y-t*dy; distance=Math.Sqrt(ax*ax+ay*ay)-r;
            }
            float a=(float)Math.Clamp(.5-distance,0,1)*p.Color.W;
            var source=new Vector4(p.Color.X*a,p.Color.Y*a,p.Color.Z*a,a);
            // Quantize after each source-over operation, matching an RGBA8 attachment store.
            int index=(y*width+x)*4; var destination=new Vector4(pixels[index],pixels[index+1],pixels[index+2],pixels[index+3])/255f; var result=source+destination*(1-a);
            pixels[index]=Byte(result.X);pixels[index+1]=Byte(result.Y);pixels[index+2]=Byte(result.Z);pixels[index+3]=Byte(result.W);
        }
    }
    /// <summary>Reports synchronous retirement.</summary>
    public RenderStatus Poll() { Check(); return disposed?RenderStatus.Disposed:RenderStatus.Success; }
    /// <summary>CPU work is retired before rendering returns; only finite timeouts in [zero, one minute] are accepted.</summary>
    public RenderStatus WaitIdle(TimeSpan timeout) { Check(); if(disposed)return RenderStatus.Disposed; return timeout<TimeSpan.Zero||timeout>TimeSpan.FromMinutes(1)?RenderStatus.InvalidInput:RenderStatus.Success; }
    /// <summary>Replaces owned image storage while retaining the backend incarnation identity.</summary>
    public RenderStatus TryResize(int width,int height) { Check(); if(disposed)return RenderStatus.Disposed; if(!Dimensions(width,height))return RenderStatus.InvalidInput; if(width==this.width&&height==this.height)return RenderStatus.Success; Allocate(width,height); return RenderStatus.Success; }
    private void Allocate(int w,int h) { var bytes=new byte[checked(w*h*4)]; pixels=bytes;width=w;height=h; }
    private static bool Dimensions(int w,int h)=>w>=0&&h>=0&&w<=8192&&h<=8192;
    private void Check() { if(Environment.CurrentManagedThreadId!=owner)throw new InvalidOperationException("Backend operations require the constructing render thread."); }
    /// <summary>Releases owned arrays; repeated disposal is harmless.</summary>
    public void Dispose() { Check(); if(disposed)return; disposed=true;pixels=[]; }
}
