using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Rendering;
using ViewportForge.Reference;
using ViewportForge.Skia;
using ViewportForge.WebGPU;
using Xunit;
namespace ViewportForge.RenderingTests;
[Collection("Native GPU ownership")]
public class ReviewRegressionTests
{
    private static bool Hardware => Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU") != "1";
    private static void Contract(IRenderBackend backend)
    {
        using (backend) {
            foreach (var timeout in new[]{Timeout.InfiniteTimeSpan,TimeSpan.FromTicks(-1),TimeSpan.MaxValue,TimeSpan.FromMinutes(1)+TimeSpan.FromTicks(1)})
                Assert.Equal(RenderStatus.InvalidInput,backend.WaitIdle(timeout));
            Assert.Equal(RenderStatus.Success,backend.WaitIdle(TimeSpan.Zero));
            ulong generation=backend.Statistics.Generation;
            Assert.Equal(RenderStatus.Success,backend.TryResize(3,4));
            Assert.Equal(generation,backend.Statistics.Generation);
            Assert.Equal(RenderStatus.Success,backend.TryResize(0,4));
            backend.Dispose();Assert.Equal(0UL,backend.Statistics.ResourceBytes);Assert.Equal(0,backend.Statistics.InFlight);
        }
    }
    [Fact] public void CpuTimeoutAndGenerationContract() { Contract(new ReferenceBackend(2,2)); Contract(new SkiaBackend(2,2)); }
    [NativeGpuFact] public void GpuTimeoutAndGenerationContract() => Contract(new WebGpuBackend(2,2, requireHardware: Hardware));
    [Fact] public void ClipAdditionUsesFloat32WireSemantics()
    {
        using var reference=new ReferenceBackend(1,1);
        reference.TryRender([Primitive.Rectangle(0,0,1,1,Vector4.One,new(.1f,0,.4f,1))],Vector4.Zero,out _);
        Assert.Equal(new byte[4],reference.Pixels.ToArray());
    }
    [NativeGpuFact] public void ExtremeAndClippedGeometryMatchesReference()
    {
        using var gpu=new WebGpuBackend(37,31,16, requireHardware: Hardware); using var reference=new ReferenceBackend(37,31);
        var clip=new Vector4(0,0,37,31);
        foreach(float magnitude in new[]{4096f,8192f}) {
            Primitive[] shapes=[Primitive.Line(-magnitude,-magnitude*.75f+.25f,magnitude,magnitude*.75f+.25f,1.3f,Vector4.One,clip),
                Primitive.Circle(-magnitude/2+20.25f,15.5f,magnitude/2,Vector4.One,clip)];
            foreach(var shape in shapes) {
                Assert.Equal(RenderStatus.Success,reference.TryRender([shape],Vector4.Zero,out _));
                Assert.Equal(RenderStatus.Success,gpu.TryRender([shape],Vector4.Zero,out _));
                byte[] actual=new byte[37*31*4];Assert.Equal(RenderStatus.Success,gpu.ReadPixels(actual));
                for(int i=0;i<actual.Length;i++)Assert.True(Math.Abs(actual[i]-reference.Pixels[i])<=2,$"magnitude {magnitude} kind {shape.Parameters.X} channel {i}: {actual[i]} vs {reference.Pixels[i]}");
            }
        }
    }
    [NativeGpuFact] public void ReservationFaultsRollbackAndPostSubmitFaultIsTerminal()
    {
        using var gpu=new WebGpuBackend(4,4,2, requireHardware: Hardware);
        foreach(var fault in new[]{BackendFault.PreEncode,BackendFault.Pass,BackendFault.Finish}) {
            gpu.FaultForTest=fault;
            ulong draws=gpu.Statistics.DrawCalls;
            Assert.Equal(RenderStatus.Busy,gpu.TryRender([Primitive.Rectangle(0,0,2,2,Vector4.One,new(0,0,4,4))],Vector4.One,out var ticket));
            Assert.Equal(draws,gpu.Statistics.DrawCalls);
            Assert.Equal(default,ticket);Assert.Equal(0,gpu.Statistics.InFlight);Assert.Contains("InvalidOperationException",gpu.LastFailure);
            gpu.FaultForTest=BackendFault.None;
            Assert.Equal(RenderStatus.Success,gpu.TryRender([],Vector4.One,out _));
            Assert.Equal(RenderStatus.Success,gpu.WaitIdle(TimeSpan.FromSeconds(10)));
        }
        gpu.FaultForTest=BackendFault.PostSubmit;
        Assert.Equal(RenderStatus.DeviceLost,gpu.TryRender([],Vector4.One,out var failed));Assert.Equal(default,failed);
        Assert.Equal(RenderStatus.DeviceLost,gpu.TryRender([],Vector4.Zero,out _));
        gpu.Dispose();Assert.Equal(0,gpu.Statistics.InFlight);
    }
    [NativeGpuFact] public void ReadbackFailuresLatchTerminalStateAndLateCallbacksAreSafe()
    {
        foreach(var fault in new[]{BackendFault.ReadTimeout,BackendFault.ReadMapFailure}) {
            using var gpu=new WebGpuBackend(4,4, requireHardware: Hardware);gpu.TryRender([],Vector4.One,out _);
            gpu.FaultForTest=fault;
            Assert.Equal(RenderStatus.DeviceLost,gpu.ReadPixels(new byte[64]));Assert.NotNull(gpu.LastFailure);
            Assert.Equal(RenderStatus.DeviceLost,gpu.ReadPixels(new byte[64]));
            Assert.Equal(RenderStatus.DeviceLost,gpu.Poll());gpu.Dispose();
        }
    }
    [NativeGpuFact] public void ResizeFailurePreservesPublishedImageAndDimensions()
    {
        using var gpu=new WebGpuBackend(4,4, requireHardware: Hardware);gpu.TryRender([],Vector4.One,out _);gpu.WaitIdle(TimeSpan.FromSeconds(10));
        gpu.FaultForTest=BackendFault.ResizeCreation;
        Assert.Equal(RenderStatus.Success,gpu.TryResize(4,4));
        Assert.Equal(RenderStatus.Busy,gpu.TryResize(5,6));Assert.Equal(4,gpu.Width);Assert.Equal(4,gpu.Height);
        gpu.FaultForTest=BackendFault.None;var pixels=new byte[64];Assert.Equal(RenderStatus.Success,gpu.ReadPixels(pixels));Assert.All(pixels,b=>Assert.Equal(255,b));
        Assert.Equal(RenderStatus.Success,gpu.TryResize(5,6));
    }
    [NativeGpuFact] public void GpuGettersRequireOwnerThread()
    {
        using var gpu=new WebGpuBackend(1,1, requireHardware: Hardware);
        foreach(Action read in new Action[]{()=>{_ = gpu.Statistics;},()=>{_ = gpu.Width;},()=>{_ = gpu.Height;}}) {
            Exception? observed=null;
            var thread=new Thread(()=>{try{read();}catch(Exception e){observed=e;}});
            thread.Start();thread.Join();Assert.IsType<InvalidOperationException>(observed);
        }
    }    [NativeGpuFact] public void FloatClipBoundaryAndHeavilyClippedBatchHaveExactPixels()
    {
        using var gpu=new WebGpuBackend(8,8,256, requireHardware: Hardware);using var reference=new ReferenceBackend(8,8,256);
        Primitive[] shapes=Enumerable.Range(0,256).Select(i=>Primitive.Rectangle(-8192,-8192,8192,8192,Vector4.One,new(.1f,0,.4f,1))).ToArray();
        shapes[0]=Primitive.Rectangle(0,0,1,1,Vector4.One,new(.1f,0,.4f,1));
        shapes[1]=Primitive.Rectangle(-4096,-4096,8192,8192,Vector4.One,new(2,3,1,1));
        Assert.Equal(RenderStatus.Success,reference.TryRender(shapes,Vector4.Zero,out _));
        Assert.Equal(RenderStatus.Success,gpu.TryRender(shapes,Vector4.Zero,out _));
        var pixels=new byte[8*8*4];Assert.Equal(RenderStatus.Success,gpu.ReadPixels(pixels));
        Assert.Equal(reference.Pixels.ToArray(),pixels);Assert.Equal(0,pixels[0]);Assert.Equal(255,pixels[(3*8+2)*4]);
    }
    [NativeGpuFact] public void WarmGpuRenderAndCompletionAllocateNoManagedBytes()
    {
        using var gpu=new WebGpuBackend(8,8,1, requireHardware: Hardware);
        Primitive[] shapes=[Primitive.Line(0,0,7,7,1,Vector4.One,new(0,0,8,8))];
        for(int i=0;i<30;i++)
            if(gpu.TryRender(shapes,Vector4.Zero,out _)!=RenderStatus.Success || gpu.WaitIdle(TimeSpan.FromSeconds(10))!=RenderStatus.Success)
                throw new InvalidOperationException("GPU allocation warmup failed.");
        long allocated=MeasureCompletedGpuFrames(gpu,shapes);
        Assert.Equal(0,allocated);
        Assert.Equal(50UL,gpu.Statistics.Submitted);Assert.Equal(50UL,gpu.Statistics.Completed);
    }
    // Assertion comparers and argument setup stay outside this measurement boundary.
    // NoInlining prevents framework work in the calling test from entering the timed allocator scope.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static long MeasureCompletedGpuFrames(WebGpuBackend gpu,Primitive[] shapes)
    {
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<20;i++)
            if(gpu.TryRender(shapes,Vector4.Zero,out _)!=RenderStatus.Success || gpu.WaitIdle(TimeSpan.FromSeconds(10))!=RenderStatus.Success)
                throw new InvalidOperationException("GPU allocation measurement frame failed.");
        return GC.GetAllocatedBytesForCurrentThread()-before;
    }
    private static byte[]? allocationEscape;
    [Fact] public void IsolatedAllocationCounterDetectsAnEscapingManagedPayload()
    {
        long allocated=MeasureKnownManagedAllocation();
        Volatile.Write(ref allocationEscape,null);
        Assert.True(allocated>=1024,$"An escaping 1024-byte payload must be observed; measured {allocated}.");
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static long MeasureKnownManagedAllocation()
    {
        long before=GC.GetAllocatedBytesForCurrentThread();
        var payload=new byte[1024];
        // Escape analysis cannot replace a globally published object with stack storage.
        Volatile.Write(ref allocationEscape,payload);GC.KeepAlive(payload);
        return GC.GetAllocatedBytesForCurrentThread()-before;
    }
    [Fact] public void FractionalCameraRoundTripsStayWithinWorldUlpBudget()
    {
        foreach(double scale in new[]{.1,.3333333333333333,1.25,17.3}) {
            var camera=new Camera2D(new(1e12,-1e12),scale);var point=new WorldPoint(1e12+17.123,-1e12+23.456);
            var anchor=new WorldPoint(17.3,23.7);var world=camera.Unproject(anchor);
            for(int i=0;i<100;i++)camera=camera.Pan(new(.25,-.75)).Pan(new(-.25,.75)).ZoomAt(anchor,1.01).ZoomAt(anchor,1/1.01);
            double ulp=Math.BitIncrement(1e12)-1e12;
            // Four world ULPs per round trip is a finite error budget, not a promise of sub-ULP precision.
            Assert.InRange(Math.Abs(camera.Unproject(anchor).X-world.X),0,400*ulp);
            var roundtrip=camera.Unproject(camera.Project(point));
            Assert.InRange(Math.Abs(roundtrip.X-point.X),0,ulp);Assert.InRange(Math.Abs(roundtrip.Y-point.Y),0,ulp);
        }
        Assert.Throws<ArgumentOutOfRangeException>(()=>new Camera2D(default,double.MaxValue).Project(new(2,0)));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new Camera2D(default,double.Epsilon).ZoomAt(default,.1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>new Camera2D(default,double.Epsilon).Unproject(new(1,0)));
        Assert.False(Primitive.Line(8193,0,0,0,1,Vector4.One,Vector4.One).IsValid);
    }
    [Fact] public void SkiaClipAdditionUsesFloat32WireSemantics()
    {
        using var skia=new SkiaBackend(1,1);
        skia.TryRender([Primitive.Rectangle(0,0,1,1,Vector4.One,new(.1f,0,.4f,1))],Vector4.Zero,out _);
        Assert.Equal(new byte[4],skia.Pixels.ToArray());
    }
}
