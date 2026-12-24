using System.Numerics;
using ViewportForge.Skia;
using ViewportForge.Rendering;
using Xunit;
namespace ViewportForge.RenderingTests;
public class SkiaTests
{
    [Fact] public void OpaqueInteriorAndClearMatchAnalyticalColors()
    {
        using var b=new SkiaBackend(8,8);
        Assert.Equal(RenderStatus.Success,b.TryRender([ReferenceTests.Shape(new(2,2,4,4))],new(0,0,1,1),out _));
        Assert.Equal(new byte[]{255,0,0,255},b.Pixels.Slice((3*8+3)*4,4).ToArray());
        Assert.Equal(new byte[]{0,0,255,255},b.Pixels[..4].ToArray());
        Assert.Equal(1UL,b.Statistics.DrawCalls);
    }
    [Fact] public void InvalidInputPreservesPixelsAndDisposedHasStatus()
    {
        var b=new SkiaBackend(2,2);
        b.TryRender([],Vector4.One,out _);
        Assert.Equal(RenderStatus.InvalidInput,b.TryRender([ReferenceTests.Shape(new(0,0,-1,1))],Vector4.Zero,out _));
        Assert.Equal(255,b.Pixels[0]);
        b.Dispose();
        Assert.Equal(RenderStatus.Disposed,b.Poll());
    }
    [Fact] public void CircleAndRoundLineInteriorsAgreeWithReference()
    {
        using var skia=new SkiaBackend(16,16);using var reference=new ViewportForge.Reference.ReferenceBackend(16,16);
        ViewportForge.Core.Primitive[] shapes=[ReferenceTests.Shape(new(2,2,6,6),1),ReferenceTests.Shape(new(9,3,9,10),2,4,color:new(0,1,0,1))];
        skia.TryRender(shapes,Vector4.Zero,out _);reference.TryRender(shapes,Vector4.Zero,out _);
        foreach(var point in new[]{(5,5),(9,6),(0,0)})
        { int offset=(point.Item2*16+point.Item1)*4;Assert.Equal(reference.Pixels.Slice(offset,4).ToArray(),skia.Pixels.Slice(offset,4).ToArray()); }
    }
    [Fact] public void WarmNativeDrawDoesNotAllocateManagedMemory()
    {
        using var b=new SkiaBackend(8,8);ViewportForge.Core.Primitive[] shapes=[ReferenceTests.Shape(new(0,0,4,4))];
        for(int i=0;i<100;i++)b.TryRender(shapes,Vector4.Zero,out _);
        long start=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<100;i++)b.TryRender(shapes,Vector4.Zero,out _);
        Assert.Equal(0,GC.GetAllocatedBytesForCurrentThread()-start);
    }
    [Fact] public void ResizeAndEmptyShapesPreserveLifecycleContract()
    {
        using var b=new SkiaBackend(2,2);b.TryRender([],Vector4.Zero,out var before);
        Assert.Equal(RenderStatus.Success,b.TryResize(1,1));
        b.TryRender([ReferenceTests.Shape(new(0,0,0,1))],Vector4.Zero,out var after);
        Assert.Equal(before.Generation,after.Generation);Assert.Equal(new byte[4],b.Pixels.ToArray());
        Assert.Equal(0UL,b.Statistics.DrawCalls);Assert.Equal(RenderStatus.InvalidInput,b.WaitIdle(TimeSpan.FromTicks(-2)));
        Assert.Equal(RenderStatus.Success,b.TryResize(0,1));Assert.Equal(RenderStatus.Suspended,b.TryRender([],Vector4.Zero,out _));
    }    [Fact] public void OpaqueAnalyticEdgeDifferenceIsBoundedForQualificationFixture()
    {
        using var skia=new SkiaBackend(16,16);using var reference=new ViewportForge.Reference.ReferenceBackend(16,16);
        ViewportForge.Core.Primitive[] p=[ReferenceTests.Shape(new(2.25f,2.25f,7,7),1),ReferenceTests.Shape(new(1.25f,12.25f,13.25f,10.25f),2,1.5f)];
        skia.TryRender(p,Vector4.Zero,out _);reference.TryRender(p,Vector4.Zero,out _);
        for(int i=0;i<skia.Pixels.Length;i++)Assert.InRange(Math.Abs(skia.Pixels[i]-reference.Pixels[i]),0,96);
    }}
