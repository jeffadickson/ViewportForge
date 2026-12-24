using System.Numerics;
using System.Runtime.InteropServices;
using ViewportForge.Rendering;
using ViewportForge.WebGPU;
using Xunit;
using Mode = WebGpuSharp.PresentMode;
namespace ViewportForge.RenderingTests;
[Collection("Native GPU ownership")]
public sealed class SurfacePresentationTests
{
    [Fact]
    public void Surface_policy_requires_support_and_preserves_fifo_by_default()
    {
        Assert.Throws<ArgumentException>(()=>WebGpuBackend.SelectPolicy([],true));
        var random=new Random(52357);
        Mode[] pool=[Mode.Mailbox,Mode.Fifo,Mode.Immediate];
        for(int trial=0;trial<512;trial++)
        {
            var offered=Enumerable.Range(0,random.Next(1,9)).Select(_=>pool[random.Next(pool.Length)]).ToArray();
            foreach(bool responsive in new[]{false,true})
            {
                var expected=responsive && offered.Contains(Mode.Mailbox)?Mode.Mailbox:
                    offered.Contains(Mode.Fifo)?Mode.Fifo:offered[0];
                Assert.Equal(expected,WebGpuBackend.SelectPolicy(offered,responsive));
            }
        }
    }

    [WindowsSurfaceGpuFact]
    public void Windows_surface_submissions_retire_and_resize_without_readback()
    {
        if(!OperatingSystem.IsWindows())return;
        nint window=CreateWindowEx(0,"STATIC","ViewportForge surface qualification",0x80000000,0,0,64,48,0,0,GetModuleHandle(null),0);
        Assert.NotEqual(0,window);
        try {
            using var backend=new WebGpuBackend(64,48,8,Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU")!="1");
            Assert.Equal(RenderStatus.InvalidInput,backend.ConfigureSurface(0));
            Assert.Equal(RenderStatus.Success,backend.ConfigureSurface(window));
            Assert.Equal(RenderStatus.Success,backend.TryRender([],new Vector4(.2f,.4f,.6f,1),out _));
            for(int i=0;i<12;i++){
                var status=backend.TryPresent();Assert.True(status is RenderStatus.Success or RenderStatus.Busy,$"{status}: {backend.LastFailure}");
                Assert.InRange(backend.PresentationStatistics.InFlight,0,3);
            }
            Drain(backend);
            Assert.True(backend.PresentationStatistics.Submitted>0);
            Assert.Equal(backend.PresentationStatistics.Submitted,backend.PresentationStatistics.Completed);
            Assert.Equal(RenderStatus.Success,backend.WaitIdle(TimeSpan.FromSeconds(10)));
            Assert.Equal(RenderStatus.Success,backend.TryResize(0,0));
            Assert.Equal(RenderStatus.Suspended,backend.TryPresent());
            Assert.Equal(RenderStatus.Success,backend.TryResize(31,19));
            Assert.Equal(RenderStatus.Success,backend.TryRender([],Vector4.One,out _));
            Assert.Equal(RenderStatus.Success,backend.TryPresent());Drain(backend);
        } finally {Assert.True(DestroyWindow(window));}
    }
    [WindowsSurfaceGpuFact]
    public void Pending_presentation_survives_target_resize_and_disposal_without_manual_drain()
    {
        int initialCallbacks=NativeCompletion.LiveStates;
        nint window=CreateWindowEx(0,"STATIC","ViewportForge pending surface ownership",0x80000000,0,0,64,48,0,0,GetModuleHandle(null),0);
        Assert.NotEqual(0,window);
        try
        {
            for(int iteration=0;iteration<3;iteration++)
            {
                using var backend=new WebGpuBackend(64,48,8,Environment.GetEnvironmentVariable("VIEWPORTFORGE_ALLOW_SOFTWARE_GPU")!="1");
                Assert.Equal(RenderStatus.Success,backend.ConfigureSurface(window));
                Assert.Equal(RenderStatus.Success,backend.TryRender([],new Vector4(.2f,.4f,.6f,1),out _));
                Assert.Equal(RenderStatus.Success,backend.WaitIdle(TimeSpan.FromSeconds(10)));
                Assert.Equal(RenderStatus.Success,backend.TryPresent());
                // WaitAnyOnly presentation callbacks have not been polled. Rendering is idle,
                // while the native presentation submission still owns its resources/userdata.
                Assert.Equal(1,backend.PresentationStatistics.InFlight);
                Assert.Equal(0,backend.Statistics.InFlight);
                Assert.Equal(RenderStatus.Success,backend.TryResize(31,19));
                Assert.Equal(31,backend.Width);Assert.Equal(19,backend.Height);
                Assert.Equal(1,backend.PresentationStatistics.InFlight);
                backend.Dispose();
                Assert.Equal(RenderStatus.Disposed,backend.Poll());
                Assert.Equal(0,backend.PresentationStatistics.InFlight);
            }
            // Callback references must retire when the native instance is released, even
            // though this test never manually drains presentation futures before disposal.
            Assert.True(SpinWait.SpinUntil(()=>NativeCompletion.LiveStates==initialCallbacks,TimeSpan.FromSeconds(10)),
                $"Callback userdata remained live: baseline={initialCallbacks}, actual={NativeCompletion.LiveStates}");
        }
        finally {Assert.True(DestroyWindow(window));}
    }
    private static void Drain(WebGpuBackend backend){var deadline=DateTime.UtcNow+TimeSpan.FromSeconds(10);while(backend.PresentationStatistics.InFlight>0 && DateTime.UtcNow<deadline){Assert.Equal(RenderStatus.Success,backend.PollPresentation());Thread.Yield();}Assert.Equal(0,backend.PresentationStatistics.InFlight);}
    [DllImport("user32",EntryPoint="CreateWindowExW",CharSet=CharSet.Unicode)]private static extern nint CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint module,nint param);
    [DllImport("kernel32",EntryPoint="GetModuleHandleW",CharSet=CharSet.Unicode)]private static extern nint GetModuleHandle(string? name);
    [DllImport("user32")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool DestroyWindow(nint h);
}

/// <summary>Windows HWND presentation requires both a Windows desktop and explicit native GPU opt-in.</summary>
public sealed class WindowsSurfaceGpuFactAttribute : FactAttribute
{
    /// <summary>Reports unsupported platforms as skipped rather than a successful no-op.</summary>
    public WindowsSurfaceGpuFactAttribute()
    {
        if(!OperatingSystem.IsWindows())Skip="Windows HWND surface qualification is unavailable on this platform.";
        else if(Environment.GetEnvironmentVariable("VIEWPORTFORGE_NATIVE_GPU_TESTS")!="1")Skip="Set VIEWPORTFORGE_NATIVE_GPU_TESTS=1 for Windows surface qualification.";
    }
}
