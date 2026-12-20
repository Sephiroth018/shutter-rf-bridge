using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Weather;

public sealed class RainMeasurementTests
{
    [Theory]
    [InlineData(0.0, 1.0, 0.01)]
    [InlineData(null, 1.0, 0.01)]
    [InlineData(0.2, 1.0, 0.2)]
    [InlineData(0.0, 0.0, 0.0)]
    [InlineData(null, 0.0, 0.0)]
    public void RaiseToDetectedRain_GaugeAndDetector_RaisesTheGaugeOnlyWhileTheDetectorIsActive(
        double? gaugeMillimetres,
        double detectorMinutes,
        double expected)
    {
        var measurement = new RainMeasurement("11035", new DateTimeOffset(2026, 12, 8, 16, 40, 0, TimeSpan.Zero),
            gaugeMillimetres, detectorMinutes);

        var millimetres = measurement.RaiseToDetectedRain(0.01);

        Assert.Equal(expected, millimetres);
    }
}
