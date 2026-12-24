namespace ViewportForge.Experiments;
/// <summary>Native WebGPU validation failure, distinct from adapter/device availability.</summary>
internal sealed class RawGpuValidationException(string message) : InvalidOperationException(message);
