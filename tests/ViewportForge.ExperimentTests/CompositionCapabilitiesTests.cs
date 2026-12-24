using Avalonia.Controls;
using ViewportForge.Experiments;
using Xunit;

namespace ViewportForge.ExperimentTests;

/// <summary>Challenges the diagnostic boundary without starting a GPU or desktop lifetime.</summary>
public sealed class CompositionCapabilitiesTests
{
    [Fact]
    public async Task NullVisualIsRejected() =>
        await Assert.ThrowsAsync<ArgumentNullException>(() => CompositionCapabilities.WriteAsync(null!));

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(30001)]
    public async Task InvalidTimeoutIsRejected(int milliseconds) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            CompositionCapabilities.WriteAsync(new Control(), TimeSpan.FromMilliseconds(milliseconds)));

    [Fact]
    public async Task UnattachedVisualDoesNotRequireGpu() =>
        await CompositionCapabilities.WriteAsync(new Control());
}
