using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ShutterRfBridge.Api;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Api;

public sealed class WeatherControllerTests : IDisposable
{
    private static readonly DateTimeOffset StepTime = NowcastResponseBuilder.CurrentStepTime;

    private readonly WeatherController _controller;
    private readonly GeoSphereSubstitute _geoSphere;

    public WeatherControllerTests()
    {
        var timeProvider = new FakeTimeProvider(StepTime);
        var log = new RainReportLog(NullLogger<RainReportLog>.Instance);
        _geoSphere = new GeoSphereSubstitute(timeProvider, log);
        var stationReporter = new StationRainReporter(_geoSphere.StationClient,
            new StationSettings([], StationSettings.DefaultDetectedRainMillimetres, []), timeProvider, log);
        _controller = new WeatherController(new ValidLocation(new Coordinates(47.5, 13.25)),
            new RainReporter(_geoSphere.NowcastCache, stationReporter, timeProvider, log), log);
    }

    public void Dispose()
    {
        _geoSphere.Dispose();
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(12.5, "12.5")]
    [InlineData(0.00001, "0")]
    [InlineData(1.23456, "1.235")]
    public async Task Rain_AnyAmount_ReturnsItWithoutExponent(double millimetres, string text)
    {
        _geoSphere.NowcastHandler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(StepTime, millimetres).Build());

        var result = await _controller.Rain(TestContext.Current.CancellationToken);

        Assert.Equal(text, result.Content);
    }

    [Fact]
    public async Task Rain_NoValue_ReturnsUnknown()
    {
        _geoSphere.NowcastHandler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(StepTime, null).Build());

        var result = await _controller.Rain(TestContext.Current.CancellationToken);

        Assert.Equal("unknown", result.Content);
    }
}
