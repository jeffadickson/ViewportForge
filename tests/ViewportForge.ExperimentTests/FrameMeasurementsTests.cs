using ViewportForge.Experiments;
using Xunit;
namespace ViewportForge.Tests;

public sealed class FrameMeasurementsTests
{
    [Fact]
    public void SummaryUsesUpperRankPercentilesAndReportsTruncation()
    {
        var samples = new FrameMeasurements(4);
        foreach (var value in new[] { 4d, 1d, 3d, 2d, 100d }) samples.Add(value, 8);
        var result = samples.Summarize();
        Assert.Equal(5, result.Total); Assert.Equal(4, result.Captured);
        Assert.Equal(3, result.P50); Assert.Equal(4, result.P95); Assert.Equal(4, result.P99);
        Assert.Equal(4, result.WorstCaptured); Assert.Equal(8, result.BytesPerCapturedFrame);
    }
    [Fact]
    public void InvalidSamplesDoNotChangeSummary()
    {
        var samples = new FrameMeasurements(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => new FrameMeasurements(0));
        foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, -1d }) Assert.Throws<ArgumentOutOfRangeException>(() => samples.Add(invalid, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => samples.Add(1, -1));
        Assert.Equal(0, samples.Summarize().Captured);
        samples.Add(0, 0);
        Assert.Equal(1, samples.Summarize().Captured);
    }
}
