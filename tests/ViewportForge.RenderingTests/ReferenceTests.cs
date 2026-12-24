using CsCheck;
using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Reference;
using ViewportForge.Rendering;
using Xunit;
namespace ViewportForge.RenderingTests;
public class ReferenceTests
{
    internal static Primitive Shape(Vector4 geometry, int kind = 0, float width = 0, Vector4? color = null, Vector4? clip = null) => new(geometry, clip ?? new(0, 0, 16, 16), color ?? new(1, 0, 0, 1), new(kind, width, 0, 0));
    [Fact] public void RectangleAndClearHaveAnalyticalPixels()
    {
        using var b = new ReferenceBackend(3, 2);
        Assert.Equal(RenderStatus.Success, b.TryRender([Shape(new(0, 0, 1, 1))], new(0, 0, 1, 1), out _));
        Assert.Equal(new byte[] {255,0,0,255, 0,0,255,255, 0,0,255,255, 0,0,255,255, 0,0,255,255, 0,0,255,255}, b.Pixels.ToArray());
    }
    [Fact] public void PaintOrderUsesPremultipliedSourceOver()
    {
        using var b = new ReferenceBackend(1, 1);
        b.TryRender([Shape(new(0,0,1,1), color:new(1,0,0,.5f)), Shape(new(0,0,1,1),color:new(0,1,0,.5f))], Vector4.Zero, out _);
        Assert.Equal(new byte[]{64,128,0,192}, b.Pixels.ToArray());
    }
    [Fact] public void MalformedFrameIsAtomic()
    {
        using var b = new ReferenceBackend(1,1,1);
        b.TryRender([], Vector4.One, out _);
        var before = b.Statistics;
        Assert.Equal(RenderStatus.InvalidInput,b.TryRender([Shape(new(float.NaN,0,1,1))],Vector4.Zero,out _));
        Assert.Equal(before,b.Statistics);
        Assert.Equal(new byte[]{255,255,255,255},b.Pixels.ToArray());
        Assert.Equal(RenderStatus.InvalidInput,b.TryRender([Shape(new(0,0,1,1)),Shape(new(0,0,1,1))],Vector4.Zero,out _));
    }
    [Fact] public void ClipIsHalfOpenAndDegenerateLineIsDisk()
    {
        using var b = new ReferenceBackend(3,1);
        b.TryRender([Shape(new(.5f,.5f,.5f,.5f),2,2,clip:new(0,0,1,1))],Vector4.Zero,out _);
        Assert.Equal(new byte[]{255,0,0,255,0,0,0,0,0,0,0,0},b.Pixels.ToArray());
    }
    [Fact] public void EmptyShapesDoNotPaint()
    {
        using var b = new ReferenceBackend(1,1);
        b.TryRender([Shape(new(.5f,.5f,0,1)),Shape(new(.5f,.5f,0,0),1),Shape(new(0,0,1,1),2,0)],Vector4.Zero,out _);
        Assert.Equal(new byte[4],b.Pixels.ToArray());
    }
    [Fact] public void ResizeSuspensionAndDisposalHaveStatuses()
    {
        var b = new ReferenceBackend(1,1);
        b.TryRender([],Vector4.Zero,out var first);
        Assert.Equal(RenderStatus.Success,b.TryResize(2,1));
        b.TryRender([],Vector4.Zero,out var second);
        Assert.Equal(first.Generation,second.Generation);
        Assert.Equal(8,b.Pixels.Length);
        Assert.Equal(RenderStatus.InvalidInput,b.TryResize(-1,1));
        Assert.Equal(RenderStatus.Success,b.TryResize(0,1));
        Assert.Equal(RenderStatus.Suspended,b.TryRender([],Vector4.Zero,out _));
        b.Dispose();
        Assert.Equal(RenderStatus.Disposed,b.Poll());
        Assert.Equal(RenderStatus.Disposed,b.TryResize(1,1));
    }
    [Fact] public void CircleBoundaryHasHalfCoverage()
    {
        using var b = new ReferenceBackend(3,1);
        b.TryRender([Shape(new(-.5f,-.5f,2,2),1)],Vector4.Zero,out _);
        Assert.Equal(new byte[]{255,0,0,255,128,0,0,128,0,0,0,0},b.Pixels.ToArray());
    }
    [Fact] public void OwnerThreadIsEnforced()
    {
        using var b=new ReferenceBackend(1,1);
        Exception? error=null;
        var thread=new Thread(()=> { try { b.Poll(); } catch(Exception ex) { error=ex; } });
        thread.Start();thread.Join();Assert.IsType<InvalidOperationException>(error);
    }
    [Fact] public void WarmRenderAllocatesNoManagedMemory()
    {
        using var b = new ReferenceBackend(8,8);
        Primitive[] p=[Shape(new(0,0,4,4))];
        for(int i=0;i<100;i++) b.TryRender(p,Vector4.Zero,out _);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100;i++) b.TryRender(p,Vector4.Zero,out _);
        Assert.Equal(0,GC.GetAllocatedBytesForCurrentThread()-start);
    }
    [Fact] public void IntegerTranslationsPreserveExactCoverage() => CsCheck.Gen.Int[-20,20].Sample(offset =>
    {
        using var b=new ReferenceBackend(4,1);
        var p=Shape(new(offset,0,1,1),clip:new(0,0,4,1));
        Assert.Equal(RenderStatus.Success,b.TryRender([p],Vector4.Zero,out _));
        for(int x=0;x<4;x++)Assert.Equal(x==offset?new byte[]{255,0,0,255}:new byte[4],b.Pixels.Slice(x*4,4).ToArray());
    },iter:200,seed:"5646120400002");
    [Theory]
    [InlineData(float.NaN)] [InlineData(float.PositiveInfinity)] [InlineData(-1f)] [InlineData(2f)]
    public void InvalidColorsAndTimeoutsAreAtomic(float value)
    {
        using var b=new ReferenceBackend(1,1);b.TryRender([],Vector4.One,out _);
        Assert.Equal(RenderStatus.InvalidInput,b.TryRender([],new(value,0,0,1),out _));
        Assert.Equal(new byte[]{255,255,255,255},b.Pixels.ToArray());
        Assert.Equal(RenderStatus.InvalidInput,b.WaitIdle(TimeSpan.FromTicks(-2)));
        Assert.Equal(RenderStatus.InvalidInput,b.WaitIdle(Timeout.InfiniteTimeSpan));
    }}
