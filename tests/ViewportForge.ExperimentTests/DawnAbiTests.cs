using System.Runtime.InteropServices;
using ViewportForge.Experiments;
using Xunit;
namespace ViewportForge.Tests;

public sealed class DawnAbiTests
{
    [Fact]
    public void Pointer64ExtensionLayoutsMatchPinnedHeader()
    {
        // Explicit sized C fields; the matching native header is independently checked by a C compiler.
        Assert.Equal(8, IntPtr.Size);
        Assert.Equal(24, Marshal.SizeOf<DawnSharedApi.AdapterLuid>());
        Assert.Equal(48, Marshal.SizeOf<DawnSharedApi.Toggles>());
        Assert.Equal(32, Marshal.SizeOf<DawnSharedApi.DxgiDescriptor>());
        Assert.Equal(24, Marshal.SizeOf<DawnSharedApi.MemoryDescriptor>());
        Assert.Equal(24, Marshal.SizeOf<DawnSharedApi.BeginState>());
        Assert.Equal(48, Marshal.SizeOf<DawnSharedApi.BeginDescriptor>());
        Assert.Equal(48, Marshal.SizeOf<DawnSharedApi.EndState>());
        Assert.Equal(24, Marshal.OffsetOf<DawnSharedApi.DxgiDescriptor>(nameof(DawnSharedApi.DxgiDescriptor.UseKeyedMutex)).ToInt32());
    }
}
