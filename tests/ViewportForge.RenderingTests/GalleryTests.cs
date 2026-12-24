using ViewportForge.Gallery;
using ViewportForge.Rendering;
using Xunit;

public class GalleryTests
{
    [Fact] public void MalformedCommandsFailBeforeBackendCreation()
    {
        Assert.Equal(RenderStatus.InvalidInput, GalleryRunner.Validate(new(BackendKind.WebGpu, 16, 16, -1, 10)));
        Assert.Equal(RenderStatus.InvalidInput, GalleryRunner.Validate(new((BackendKind)99, 16, 16, 1, 10)));
        Assert.Equal(RenderStatus.InvalidInput, GalleryRunner.Validate(new(BackendKind.Reference, 16, 16, 1, 0)));
    }
    [Fact] public void PublicEntryPointRendersMeasuredFramesWithBoundedPayload()
    {
        var result = GalleryRunner.Execute(new(BackendKind.Reference, 64, 48, 32, 10));
        Assert.Equal(RenderStatus.Success, result.Status);
        Assert.Equal(10, result.Frames); Assert.Equal(0, result.AllocatedBytes);
        Assert.True(result.P99Milliseconds >= result.P50Milliseconds);
        Assert.True(result.ResourceBytes > 0);
    }
}
