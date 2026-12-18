using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ShutterRfBridge.Api;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Api;

public sealed class WeatherControllerTests : IDisposable
{
    private static readonly DateTimeOffset StepTime = NowcastResponseBuilder.CurrentStepTime;

    private readonly NowcastCache _cache;
    private readonly WeatherController _controller;
    private readonly SubstitutableHttpMessageHandler _handler = Substitute.For<SubstitutableHttpMessageHandler>();
    private readonly HttpClient _httpClient;

    public WeatherControllerTests()
    {
        _httpClient = new HttpClient(_handler);
        var timeProvider = new FakeTimeProvider(StepTime);
        var log = new RainReportLog(NullLogger<RainReportLog>.Instance);
        _cache = new NowcastCache(
            new NowcastClient(HttpClientFactorySubstitute.Returning(NowcastClient.HttpClientName, _httpClient)),
            timeProvider, log);
        _controller = new WeatherController(new ValidLocation(new Coordinates(47.5, 13.25)),
            new RainReporter(_cache, new StationMeasurementClient(Substitute.For<IHttpClientFactory>()),
                new StationSettings([], StationSettings.DefaultDetectedRainMillimetres, []), timeProvider, log), log);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _httpClient.Dispose();
        _handler.Dispose();
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(12.5, "12.5")]
    [InlineData(0.00001, "0")]
    [InlineData(1.23456, "1.235")]
    public async Task Rain_AnyAmount_ReturnsItWithoutExponent(double millimetres, string text)
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, millimetres).Build());

        var result = await _controller.Rain(TestContext.Current.CancellationToken);

        Assert.Equal(text, result.Content);
    }

    [Fact]
    public async Task Rain_NoValue_ReturnsUnknown()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, null).Build());

        var result = await _controller.Rain(TestContext.Current.CancellationToken);

        Assert.Equal("unknown", result.Content);
    }
}
