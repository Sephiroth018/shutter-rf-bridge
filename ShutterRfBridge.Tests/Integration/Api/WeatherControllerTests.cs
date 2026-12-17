using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using ShutterRfBridge.Tests.Common;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Integration.Api;

public sealed class WeatherControllerTests : IAsyncDisposable
{
    private static readonly DateTimeOffset StepTime = NowcastResponseBuilder.CurrentStepTime;
    private static readonly DateTimeOffset Now = StepTime.AddMinutes(14);

    private readonly BridgeApplication _application = new();

    public WeatherControllerTests()
    {
        _application.ReplaceService<TimeProvider>(new FakeTimeProvider(Now));
    }

    public async ValueTask DisposeAsync()
    {
        await _application.DisposeAsync();
    }

    [Fact]
    public async Task Rain_CurrentStep_ReturnsItsAmountAsPlainText()
    {
        _application.NowcastHandler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(StepTime, 0.3).Build());

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal(StatusCodes.Status200OK, response.StatusCode);
        Assert.StartsWith("text/plain", response.ContentType, StringComparison.Ordinal);
        Assert.Equal("0.3", await response.ReadBody());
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
        var logger = new FakeLogger<RainReportLog>();
        _application.ReplaceService(new RainReportLog(logger));
        _application.SetSetting("Weather:Location:Latitude", "91");

        await _application.GetAsync("/weather/rain");

        Assert.Equal([(LogLevel.Error, Message), (LogLevel.Warning, Message)],
            logger.Collector.GetSnapshot().Select(record => (record.Level, record.Message)));
    }
}
