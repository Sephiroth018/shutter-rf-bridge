using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Weather;

public sealed class RainReportLogTests
{
    private readonly RainReportLog _log;
    private readonly FakeLogger<RainReportLog> _logger = new();

    public RainReportLogTests()
    {
        _log = new RainReportLog(_logger);
    }

    [Fact]
    public void RecordAmount_AnyAmount_LogsItAtDebug()
    {
        _log.RecordAmount(0.3);

        Assert.Equal([(LogLevel.Debug, "Rain: 0.3 mm")], LoggedEntries());
    }

    [Fact]
    public void RecordNoNowcastRain_Again_LogsAWarningEachTime()
    {
        _log.RecordNoNowcastRain("request failed");

        _log.RecordNoNowcastRain("unreadable response");

        Assert.Equal(
            [
                (LogLevel.Warning, "No rain data from the nowcast: request failed"),
                (LogLevel.Warning, "No rain data from the nowcast: unreadable response")
            ],
            LoggedEntries());
    }

    [Fact]
    public void RecordInvalidStationSetting_AnyProblem_LogsItAsAnError()
    {
        _log.RecordInvalidStationSetting("Weather:Stations off, not a list: \"11035\"");

        Assert.Equal([(LogLevel.Error, "Invalid station setting: Weather:Stations off, not a list: \"11035\"")],
            LoggedEntries());
    }

    [Fact]
    public void RecordInvalidLocation_AnyProblem_LogsItAtTheGivenLevel()
    {
        _log.RecordInvalidLocation(LogLevel.Warning, "Weather:Location missing");

        Assert.Equal([(LogLevel.Warning, "No rain data, invalid location: Weather:Location missing")],
            LoggedEntries());
    }

    private IReadOnlyList<(LogLevel Level, string Message)> LoggedEntries() =>
        _logger.Collector.GetLevelsAndMessages();
}
