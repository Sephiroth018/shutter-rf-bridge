using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using ShutterRfBridge.Tests.Common;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Integration.Api;

public sealed class WeatherControllerTests : IAsyncDisposable
{
    private readonly IntegrationTestApplication _application = new();

    public async ValueTask DisposeAsync()
    {
        await _application.DisposeAsync();
    }

    [Fact]
    public async Task Rain_CurrentStep_ReturnsItsAmountAsPlainText()
    {
        var stepTime = NowcastResponseBuilder.CurrentStepTime;
        _application.ReplaceService<TimeProvider>(new FakeTimeProvider(stepTime));
        _application.NowcastHandler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(stepTime, 0.3).Build());

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal(StatusCodes.Status200OK, response.StatusCode);
        Assert.StartsWith("text/plain", response.ContentType, StringComparison.Ordinal);
        Assert.Equal("0.3", await response.ReadBody());
    }

    [Fact]
    public async Task Rain_StationDetectingRainTheNowcastMisses_ReturnsTheDetectedRain()
    {
        var stepTime = NowcastResponseBuilder.CurrentStepTime;
        _application.ReplaceService<TimeProvider>(new FakeTimeProvider(stepTime));
        _application.SetSetting("Weather:Stations:0", "11035");
        _application.NowcastHandler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(stepTime, 0).Build());
        _application.StationHandler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(stepTime.AddMinutes(-10))
            .WithStation("11035", [0.0], [10])
            .Build());

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal("0.01", await response.ReadBody());
    }

    [Fact]
    public async Task Rain_InvalidLocationWithStations_ReturnsAnErrorWithoutAskingTheStations()
    {
        _application.SetSetting("Weather:Location:Latitude", "91");
        _application.SetSetting("Weather:Stations:0", "11035");

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal(StatusCodes.Status500InternalServerError, response.StatusCode);
        await _application.StationHandler.ReceivedRequests(0);
    }

    [Fact]
    public async Task Rain_InvalidLocation_ReturnsAnErrorWithoutTheProblem()
    {
        _application.SetSetting("Weather:Location:Latitude", "91");

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal((StatusCodes.Status500InternalServerError, string.Empty),
            (response.StatusCode, await response.ReadBody()));
    }

    [Fact]
    public async Task Rain_InvalidLocation_LogsTheProblemAtStartupAndWithTheRequest()
    {
        const string Message = "No rain data, invalid location: Weather:Location:Latitude 91 out of range";
        _application.SetSetting("Weather:Location:Latitude", "91");

        await _application.GetAsync("/weather/rain");

        Assert.Equal([(LogLevel.Error, Message), (LogLevel.Warning, Message)],
            _application.GetLogRecords<RainReportLog>().Select(record => (record.Level, record.Message)));
    }
}
