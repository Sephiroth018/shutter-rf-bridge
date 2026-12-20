namespace ShutterRfBridge.Weather;

/// <summary>Logs an error at startup for each problem in the <see cref="StationSettings" />; the rain is reported anyway.</summary>
internal sealed class StationSettingsStartupCheck : IHostedService
{
    private readonly RainReportLog _log;
    private readonly StationSettings _settings;

    public StationSettingsStartupCheck(StationSettings settings, RainReportLog log)
    {
        _settings = settings;
        _log = log;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var problem in _settings.Problems)
        {
            _log.RecordInvalidStationSetting(problem);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
