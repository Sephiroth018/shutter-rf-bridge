using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Weather;

public sealed class StationSettingsStartupCheckTests
{
    private readonly FakeLogger<RainReportLog> _logger = new();

    [Fact]
    public async Task StartAsync_Problems_LogsAnErrorForEach()
    {
        var check = new StationSettingsStartupCheck(
            new StationSettings([], StationSettings.DefaultDetectedRainMillimetres, ["first", "second"]),
            new RainReportLog(_logger));

        await check.StartAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                (LogLevel.Error, "Invalid station setting: first"),
                (LogLevel.Error, "Invalid station setting: second")
            ],
            _logger.Collector.GetLevelsAndMessages());
    }

    [Fact]
    public async Task StartAsync_NoProblems_LogsNothing()
    {
        var check = new StationSettingsStartupCheck(
            new StationSettings(["11035"], StationSettings.DefaultDetectedRainMillimetres, []),
            new RainReportLog(_logger));

        await check.StartAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, _logger.Collector.Count);
    }
}
