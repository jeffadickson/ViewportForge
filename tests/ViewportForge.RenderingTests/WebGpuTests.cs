using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Rendering;
using ViewportForge.WebGPU;
using Xunit;
namespace ViewportForge.RenderingTests;
[Collection("Native GPU ownership")]
public sealed class WebGpuTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static bool Hardware => Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU") != "1";
    [Fact] public void Invalid_configuration_is_rejected_before_native_initialization()
    {
        int nativeStates=NativeCompletion.LiveStates;
        Assert.Throws<ArgumentOutOfRangeException>(() => new WebGpuBackend(-1, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WebGpuBackend(8, 8193));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WebGpuBackend(8, 8, 0));
        Assert.Equal(nativeStates,NativeCompletion.LiveStates);
    }
    [NativeGpuFact] public void Native_primitives_match_independent_reference_and_slots_are_bounded()
    {
        using var gpu = new WebGpuBackend(41, 29, 8, Hardware);
        output.WriteLine($"Adapter: {gpu.AdapterDescription}; physical={gpu.IsHardware}");
        using var reference = new ViewportForge.Reference.ReferenceBackend(41, 29);
        Vector4 clip = new(0,0,41,29);
        Primitive[] items = [Primitive.Rectangle(1.25f,2.75f,14.5f,11.25f,new(.9f,.1f,.2f,.7f),clip),
            Primitive.Circle(21.1f,15.8f,8.4f,new(.2f,.8f,.3f,.6f),new(8,3,28,22)),
            Primitive.Line(3.1f,25.2f,35.7f,4.3f,3.7f,new(.2f,.1f,1,.8f),clip),
            Primitive.Line(34.3f,24.2f,34.3f,24.2f,4.8f,Vector4.One,clip)];
        Assert.Equal(RenderStatus.InvalidInput,gpu.TryRender([],new Vector4(float.NaN),out _));
        Assert.Equal(RenderStatus.InvalidInput,gpu.TryRender([Primitive.Rectangle(0,0,-1,4,Vector4.One,clip)],Vector4.Zero,out _));
        Assert.Equal(0UL,gpu.Statistics.Submitted);
        Vector4 clear = new(.1f,.2f,.3f,.4f);
        Assert.Equal(RenderStatus.Success, reference.TryRender(items, clear, out _));
        for(int i=0;i<3;i++) Assert.Equal(RenderStatus.Success,gpu.TryRender(items,clear,out _));
        Assert.Equal(RenderStatus.Busy,gpu.TryRender(items,clear,out _));
        Assert.Equal(RenderStatus.Busy,gpu.TryResize(32,32));
        byte[] pixels=new byte[41*29*4]; Assert.Equal(RenderStatus.Success,gpu.ReadPixels(pixels));
        var expected=reference.Pixels;
        for(int i=0;i<pixels.Length;i++) Assert.True(Math.Abs(pixels[i]-expected[i])<=2,$"channel {i}: GPU={pixels[i]}, CPU={expected[i]}");
        Assert.Equal(3UL,gpu.Statistics.Submitted);Assert.Equal(3UL,gpu.Statistics.Completed);
        Assert.Equal(RenderStatus.Success,gpu.TryResize(23,17));
        Assert.Equal(RenderStatus.Success,gpu.TryRender(items,clear,out _));
        Assert.Equal(RenderStatus.Success,gpu.ReadPixels(new byte[23*17*4]));
    }
    [NativeGpuFact] public void Native_clear_readback_resize_and_device_isolation()
    {
        using var first = new WebGpuBackend(17, 13, 4, Hardware);
        using var second = new WebGpuBackend(17, 13, 4, Hardware);
        Assert.Equal(RenderStatus.Success, first.TryRender([], new Vector4(1,0,0,1), out _));
        byte[] pixels = new byte[17*13*4];
        Assert.Equal(RenderStatus.Success, first.ReadPixels(pixels));
        for (int i=0;i<pixels.Length;i+=4) Assert.Equal(new byte[]{255,0,0,255}, pixels.AsSpan(i,4).ToArray());
        Assert.Equal(RenderStatus.Success, first.TryResize(0,0));
        Assert.Equal(RenderStatus.Suspended, first.TryRender([], Vector4.Zero, out _));
        first.DestroyDeviceForTest();
        Assert.Equal(RenderStatus.DeviceLost, first.Poll());
        Assert.Equal(RenderStatus.Success, second.TryRender([], Vector4.One, out _));
        Assert.Equal(RenderStatus.Success, second.WaitIdle(TimeSpan.FromSeconds(10)));
    }
}

public sealed class NativeGpuFactAttribute : FactAttribute { public NativeGpuFactAttribute() { if(Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS")!="1") Skip="Opt-in physical GPU qualification: set VIEWPORTFORGE_NATIVE_GPU_TESTS=1"; } }




[CollectionDefinition("Native GPU ownership", DisableParallelization = true)]
public sealed class NativeGpuOwnershipCollection { }
