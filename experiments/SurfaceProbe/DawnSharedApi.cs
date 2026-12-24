using System.Runtime.InteropServices;
using WebGpuSharp;
using WebGpuSharp.FFI;
namespace ViewportForge.Experiments;

/// <summary>Narrow Dawn-only ABI from matched m155/42d0e90 header; not a portable WebGPU API.</summary>
internal static unsafe partial class DawnSharedApi
{
    internal const FeatureName SharedDxgi = (FeatureName)0x00050022;
    [StructLayout(LayoutKind.Sequential)] internal struct AdapterLuid { internal ChainedStruct Chain; internal long Luid; }
    [StructLayout(LayoutKind.Sequential)] internal struct Toggles { internal ChainedStruct Chain; internal nuint EnabledCount; internal byte** Enabled; internal nuint DisabledCount; internal byte** Disabled; }
    [StructLayout(LayoutKind.Sequential)] internal struct DxgiDescriptor { internal ChainedStruct Chain; internal nint Handle; internal uint UseKeyedMutex; }
    [StructLayout(LayoutKind.Sequential)] internal struct MemoryDescriptor { internal ChainedStruct* Next; internal StringViewFFI Label; }
    [StructLayout(LayoutKind.Sequential)] internal struct BeginState { internal ChainedStruct Chain; internal uint RequiresFence; }
    [StructLayout(LayoutKind.Sequential)] internal struct BeginDescriptor { internal ChainedStruct* Next; internal uint ConcurrentRead, Initialized; internal nuint FenceCount; internal nint Fences; internal nuint ValueCount; internal nint Values; }
    [StructLayout(LayoutKind.Sequential)] internal struct EndState { internal ChainedStruct* Next; internal uint Initialized; internal nuint FenceCount; internal nint Fences; internal nuint ValueCount; internal nint Values; }
    [LibraryImport("webgpu_dawn", EntryPoint = "wgpuDeviceImportSharedTextureMemory")] internal static partial nint Import(nuint device, MemoryDescriptor* descriptor);
    [LibraryImport("webgpu_dawn", EntryPoint = "wgpuSharedTextureMemoryCreateTexture")] internal static partial nuint CreateTexture(nint memory, TextureDescriptorFFI* descriptor);
    [LibraryImport("webgpu_dawn", EntryPoint = "wgpuSharedTextureMemoryBeginAccess")] internal static partial Status Begin(nint memory, nuint texture, BeginDescriptor* descriptor);
    [LibraryImport("webgpu_dawn", EntryPoint = "wgpuSharedTextureMemoryEndAccess")] internal static partial Status End(nint memory, nuint texture, EndState* state);
    [LibraryImport("webgpu_dawn", EntryPoint = "wgpuSharedTextureMemoryEndAccessStateFreeMembers")] internal static partial void FreeEnd(EndState state);
    [LibraryImport("webgpu_dawn", EntryPoint = "wgpuSharedTextureMemoryRelease")] internal static partial void Release(nint memory);
}

/// <summary>Serialized Windows D3D11 shared-texture WebGPU producer for the composition decision experiment.</summary>
/// <remarks>The NT handle and texture are borrowed. Consumer key0 must be released before Render; await consumer retirement before disposal.</remarks>
public sealed class DawnSharedTextureRenderer : IDisposable
{
    private readonly RawGpuProbe probe;
    /// <summary>Imports a matching-adapter keyed-mutex BGRA8 NT texture. Uses the exact pinned Dawn extension ABI.</summary>
    public DawnSharedTextureRenderer(nint ntSharedHandle, long adapterLuid, int width, int height)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Dawn DXGI bridge is Windows-only");
        if (ntSharedHandle == 0) throw new ArgumentException("A live NT shared handle is required", nameof(ntSharedHandle));
        probe = new(width, height, 16384, requireHardware: true, uploaded: true, sharedHandle: ntSharedHandle, adapterLuid: adapterLuid);
    }
    /// <summary>Renders and completes producer access before the serialized consumer can acquire key0.</summary>
    public void Render() => probe.Render();
    /// <summary>Releases WebGPU references; caller retains responsibility for the shared NT handle.</summary>
    public void Dispose()
    {
        probe.Dispose();
        if (probe.Acquired != probe.Released) throw new InvalidOperationException("Shared producer application references are unbalanced");
    }
}
