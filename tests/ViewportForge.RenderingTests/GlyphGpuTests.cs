using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Rendering;
using ViewportForge.Text;
using ViewportForge.WebGPU;
using Xunit;
namespace ViewportForge.RenderingTests;
[Collection("Native GPU ownership")]
public sealed class GlyphGpuTests
{
    private static bool RequireHardware => Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU") != "1";
    [NativeGpuFact] public void WarmGlyphSubmissionAndCompletionAllocateNoManagedBytes()
    {
        using var atlas=new GlyphAtlas();atlas.TryAdd(new(1,1,12),1,1,0,0,new byte[]{255},out var e);
        var snapshot=atlas.CreateSnapshot();GlyphQuad[] glyphs=[GlyphQuad.Create(e,0,0,Vector4.One,new(0,0,4,4))];DrawRange[] ranges=[new(RenderBatchKind.Glyphs,0,1)];
        using var gpu=new WebGpuBackend(4,4,2,RequireHardware);
        for(int i=0;i<30;i++){Assert.Equal(RenderStatus.Success,gpu.TryRender([],snapshot,glyphs,ranges,Vector4.Zero,out _));Assert.Equal(RenderStatus.Success,gpu.WaitIdle(TimeSpan.FromSeconds(10)));}
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<20;i++){gpu.TryRender([],snapshot,glyphs,ranges,Vector4.Zero,out _);gpu.WaitIdle(TimeSpan.FromSeconds(10));}
        Assert.Equal(0,GC.GetAllocatedBytesForCurrentThread()-before);
        Assert.Equal(50UL,gpu.Statistics.Submitted);Assert.Equal(50UL,gpu.Statistics.Completed);
    }
    [NativeGpuFact] public void IndependentMaskOracleOrderingAndAppendResidency()
    {
        using var atlas=new GlyphAtlas();atlas.TryAdd(new(1,1,12),2,2,0,0,new byte[]{255,128,64,0},out var e);
        var snap=atlas.CreateSnapshot();using var gpu=new WebGpuBackend(8,8,8,RequireHardware);
        GlyphQuad[] glyphs=[GlyphQuad.Create(e,2,2,new(1,0,0,1),new(0,0,8,8))];
        Primitive[] shapes=[Primitive.Rectangle(0,0,8,8,new(0,0,1,1),new(0,0,8,8)),Primitive.Rectangle(2,2,1,1,new(0,1,0,1),new(0,0,8,8))];
        DrawRange[] ranges=[new(RenderBatchKind.Primitives,0,1),new(RenderBatchKind.Glyphs,0,1),new(RenderBatchKind.Primitives,1,1)];
        Assert.Equal(RenderStatus.Success,gpu.TryRender(shapes,snap,glyphs,ranges,Vector4.Zero,out _));
        var bytes=new byte[256];Assert.Equal(RenderStatus.Success,gpu.ReadPixels(bytes));
        Assert.Equal(new byte[]{0,255,0,255},bytes.AsSpan((2*8+2)*4,4).ToArray());
        Assert.InRange(bytes[(2*8+3)*4],127,129);Assert.InRange(bytes[(2*8+3)*4+2],126,128);
        Assert.InRange(bytes[(3*8+2)*4],63,65);Assert.Equal(new byte[]{0,0,255,255},bytes.AsSpan((3*8+3)*4,4).ToArray());
        ulong uploaded=gpu.Statistics.UploadedBytes;
        Assert.Equal(RenderStatus.Success,gpu.TryRender(shapes,snap,glyphs,ranges,Vector4.Zero,out _));
        Assert.Equal(uploaded+192,gpu.Statistics.UploadedBytes);
        using var replacement=new GlyphAtlas();
        Assert.Equal(RenderStatus.Busy,gpu.TryRender([],replacement.CreateSnapshot(),[],[],Vector4.Zero,out _));
        Assert.Equal(RenderStatus.Success,gpu.WaitIdle(TimeSpan.FromSeconds(10)));
        Assert.Equal(RenderStatus.Success,gpu.TryResize(10,10));
        Assert.Equal(RenderStatus.Success,gpu.TryRender(shapes,snap,glyphs,ranges,Vector4.Zero,out _));
        Assert.Equal(RenderStatus.Success,gpu.ReadPixels(new byte[400]));
    }
    [NativeGpuFact] public void MalformedGlyphAndRangeAreRejectedBeforeWrites()
    {
        using var atlas=new GlyphAtlas();atlas.TryAdd(new(1,1,12),1,1,0,0,new byte[]{255},out var e);
        var snap=atlas.CreateSnapshot();using var gpu=new WebGpuBackend(4,4,2,RequireHardware);
        var q=GlyphQuad.Create(e,0,0,Vector4.One,new(0,0,4,4));
        foreach(var r in new[]{new DrawRange(RenderBatchKind.Glyphs,-1,1),new DrawRange((RenderBatchKind)9,0,1),new DrawRange(RenderBatchKind.Glyphs,0,int.MaxValue)})
            Assert.Equal(RenderStatus.InvalidInput,gpu.TryRender([],snap,[q],[r],Vector4.Zero,out _));
        var bad=new GlyphQuad(q.Geometry with {Z=2},q.Clip,q.Color,q.Parameters);
        Assert.Equal(RenderStatus.InvalidInput,gpu.TryRender([],snap,[bad],[new(RenderBatchKind.Glyphs,0,1)],Vector4.Zero,out _));
        Assert.Equal(0UL,gpu.Statistics.UploadedBytes);Assert.Equal(0UL,gpu.Statistics.Submitted);
        Assert.Equal(RenderStatus.InvalidInput,gpu.TryRender([],snap,[q],new DrawRange[257],Vector4.Zero,out _));
    }
    [NativeGpuFact] public void SeededMaskPixelsAndHalfOpenClipMatchIndependentOracle()
    {
        // This reference uses compact source bytes and scalar source-over, not shader UV arithmetic.
        var random=new Random(56461206);using var atlas=new GlyphAtlas();using var gpu=new WebGpuBackend(16,16,4,RequireHardware);
        for(ushort iteration=1;iteration<=12;iteration++)
        {
            int w=random.Next(1,8),h=random.Next(1,8),x=random.Next(-2,10),y=random.Next(-2,10);byte[] mask=new byte[w*h];random.NextBytes(mask);
            atlas.TryAdd(new(1,iteration,12),w,h,0,0,mask,out var e);var clip=new Vector4(.1f,.1f,10.4f,9.4f);
            var color=new Vector4(.8f,.2f,.6f,.7f);var clear=new Vector4(.1f,.3f,.9f,.4f);
            Assert.Equal(RenderStatus.Success,gpu.TryRender([],atlas.CreateSnapshot(),[GlyphQuad.Create(e,x,y,color,clip)],[new(RenderBatchKind.Glyphs,0,1)],clear,out _));
            byte[] actual=new byte[16*16*4];Assert.Equal(RenderStatus.Success,gpu.ReadPixels(actual));
            for(int py=0;py<16;py++)for(int px=0;px<16;px++)
            {
                bool inside=px>=x&&px<x+w&&py>=y&&py<y+h&&px+.5f>=clip.X&&py+.5f>=clip.Y&&px+.5f<clip.X+clip.Z&&py+.5f<clip.Y+clip.W;
                float alpha=inside?mask[(py-y)*w+px-x]/255f*color.W:0;
                var expected=new Vector4(color.X*alpha+clear.X*clear.W*(1-alpha),color.Y*alpha+clear.Y*clear.W*(1-alpha),color.Z*alpha+clear.Z*clear.W*(1-alpha),alpha+clear.W*(1-alpha));
                for(int channel=0;channel<4;channel++)Assert.InRange(Math.Abs(actual[(py*16+px)*4+channel]-MathF.Round(expected[channel]*255)),0,2);
            }
        }
    }
    [NativeGpuFact] public void EveryAtlasRowAndFinalCellMatchCompactMaskOracle()
    {
        using var atlas=new GlyphAtlas();GlyphQuad[] glyphs=new GlyphQuad[256];var clip=new Vector4(0,0,16,16);
        for(int i=0;i<256;i++)
        {
            Assert.Equal(TextStatus.Success,atlas.TryAdd(new(1,(ushort)(i+1),12),1,1,0,0,new byte[]{(byte)i},out var e));
            glyphs[i]=GlyphQuad.Create(e,i%16,i/16,Vector4.One,clip);
        }
        using var gpu=new WebGpuBackend(16,16,256,RequireHardware);
        Assert.Equal(RenderStatus.Success,gpu.TryRender([],atlas.CreateSnapshot(),glyphs,[new(RenderBatchKind.Glyphs,0,256)],Vector4.Zero,out _));
        var bytes=new byte[16*16*4];Assert.Equal(RenderStatus.Success,gpu.ReadPixels(bytes));
        for(int i=0;i<256;i++)for(int channel=0;channel<4;channel++)Assert.InRange(Math.Abs(bytes[i*4+channel]-i),0,1);
    }
    [NativeGpuFact] public void AppendOlderSnapshotReplacementAndFailureRetirement()
    {
        using var atlas=new GlyphAtlas();atlas.TryAdd(new(1,1,12),1,1,0,0,new byte[]{255},out var first);
        var old=atlas.CreateSnapshot();atlas.TryAdd(new(1,2,12),1,1,0,0,new byte[]{128},out var second);var newer=atlas.CreateSnapshot();
        using var gpu=new WebGpuBackend(4,4,2,RequireHardware);var clip=new Vector4(0,0,4,4);
        DrawRange[] range=[new(RenderBatchKind.Glyphs,0,1)];
        Assert.Equal(RenderStatus.Success,gpu.TryRender([],newer,[GlyphQuad.Create(second,0,0,Vector4.One,clip)],range,Vector4.Zero,out _));
        var bytes=new byte[64];Assert.Equal(RenderStatus.Success,gpu.ReadPixels(bytes));Assert.InRange(bytes[0],127,129);
        ulong uploaded=gpu.Statistics.UploadedBytes;
        Assert.Equal(RenderStatus.Success,gpu.TryRender([],old,[GlyphQuad.Create(first,0,0,Vector4.One,clip)],range,Vector4.Zero,out _));
        Assert.Equal(RenderStatus.Success,gpu.ReadPixels(bytes));Assert.Equal(255,bytes[0]);Assert.Equal(uploaded+64,gpu.Statistics.UploadedBytes);
        using var replacement=new GlyphAtlas();replacement.TryAdd(new(2,1,12),1,1,0,0,new byte[]{33},out var other);var replacementSnapshot=replacement.CreateSnapshot();
        gpu.FaultForTest=BackendFault.Pass;
        Assert.Equal(RenderStatus.Busy,gpu.TryRender([],replacementSnapshot,[GlyphQuad.Create(other,0,0,Vector4.One,clip)],range,Vector4.Zero,out _));
        Assert.Equal(0,gpu.Statistics.InFlight);gpu.FaultForTest=BackendFault.None;
        Assert.Equal(RenderStatus.Success,gpu.TryRender([],replacementSnapshot,[GlyphQuad.Create(other,0,0,Vector4.One,clip)],range,Vector4.Zero,out _));
        Assert.Equal(RenderStatus.Success,gpu.ReadPixels(bytes));Assert.InRange(bytes[0],32,34);
        gpu.DestroyDeviceForTest();Assert.Equal(RenderStatus.DeviceLost,gpu.TryRender([],old,[],[],Vector4.Zero,out _));
    }
}
