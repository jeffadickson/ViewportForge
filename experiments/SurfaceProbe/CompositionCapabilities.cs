using Avalonia;
using Avalonia.Rendering.Composition;

namespace ViewportForge.Experiments;

/// <summary>Reports advertised interop from the compositor actually attached to a visual.</summary>
internal static class CompositionCapabilities
{
    /// <summary>
    /// Writes one bounded capability result without allocating or importing producer resources.
    /// Call on the UI thread after attachment. Advertisement does not establish working sharing.
    /// </summary>
    internal static async Task WriteAsync(Visual visual, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(visual);
        var bound = timeout ?? TimeSpan.FromSeconds(5);
        if (bound <= TimeSpan.Zero || bound > TimeSpan.FromSeconds(30))
            throw new ArgumentOutOfRangeException(nameof(timeout), "Capability wait must be greater than zero and at most 30 seconds.");

        var attached = ElementComposition.GetElementVisual(visual);
        if (attached is null)
        {
            Write("status=unattached");
            return;
        }

        try
        {
            // No resource imports occur, and timeout does not imply cancellation of the compositor query.
            // Retain an observer so an eventual failure after timeout is still explicitly consumed.
            var query = attached.Compositor.TryGetCompositionGpuInterop().AsTask();
            _ = query.ContinueWith(static failed => { _ = failed.Exception; },
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            var interop = await query.WaitAsync(bound);
            if (interop is null)
            {
                Write("status=unavailable");
                return;
            }

            var imageTypes = string.Join(",", interop.SupportedImageHandleTypes.Select(type =>
                $"{type}:{interop.GetSynchronizationCapabilities(type)}"));
            var semaphoreTypes = string.Join(",", interop.SupportedSemaphoreTypes);
            Write($"status=advertised isLost={interop.IsLost} deviceLuidHex={ToHex(interop.DeviceLuid)} " +
                $"deviceUuidHex={ToHex(interop.DeviceUuid)} imageTypes=[{imageTypes}] semaphoreTypes=[{semaphoreTypes}]");
        }
        catch (TimeoutException)
        {
            Write(FormattableString.Invariant($"status=timeout timeoutMilliseconds={bound.TotalMilliseconds}"));
        }
        catch (Exception error)
        {
            // This diagnostic boundary reports unsupported/failed queries without hiding the error type.
            Write($"status=failed errorType={error.GetType().FullName} message={error.Message}");
        }
    }

    private static string ToHex(byte[]? identity) => identity is null ? "unknown" : Convert.ToHexString(identity);

    private static void Write(string result) => Console.WriteLine("composition-capabilities qualification=capability-advertisement-only " + result);
}
