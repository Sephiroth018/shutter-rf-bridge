namespace ShutterRfBridge.Weather;

/// <summary>
///     Reports the rain the configured stations measure now, from the <see cref="StationMeasurementClient" />. Why
///     stations have no value is logged.
/// </summary>
public class StationRainReporter
{
    /// <summary>
    ///     How long a request waits for the measurements: the endpoint answers quickly, unlike the nowcast's (confirmed
    ///     in the running API).
    /// </summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    // A measurement comes every 10 minutes, less than 5 minutes after its interval ends (confirmed in the running
    // API), so an older one means several are missing.
    private static readonly TimeSpan MeasurementAgeLimit = TimeSpan.FromMinutes(30);

    private readonly StationMeasurementClient _client;
    private readonly RainReportLog _log;
    private readonly StationSettings _settings;
    private readonly TimeProvider _timeProvider;

    public StationRainReporter(
        StationMeasurementClient client,
        StationSettings settings,
        TimeProvider timeProvider,
        RainReportLog log)
    {
        _client = client;
        _settings = settings;
        _timeProvider = timeProvider;
        _log = log;
    }

    /// <summary>
    ///     The millimetres of rain in the heaviest of the configured stations' latest 10-minute measurements, or
    ///     <see langword="null" /> when no station has one or none is configured.
    /// </summary>
    public async Task<double?> ReportAsync(CancellationToken cancellationToken)
    {
        // GeoSphere rejects a request without stations.
        if (_settings.StationIds.Count == 0)
        {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        using var timeout = new CancellationTokenSource(WaitLimit, _timeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        IReadOnlyList<RainMeasurement> measurements;
        try
        {
            measurements = await _client.GetLatestAsync(_settings.StationIds, cancellation.Token);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
                                          && GeoSphereRequest.DescribeFailure(exception) is { } reason)
        {
            _log.RecordNoStationRain(reason);
            return null;
        }

        // Max leaves out the stations without a value, and is null when none has one.
        return _settings.StationIds.Select(stationId => MeasuredRain(stationId, measurements, now)).Max();
    }

    private double? MeasuredRain(string stationId, IReadOnlyList<RainMeasurement> measurements, DateTimeOffset now)
    {
        if (measurements.FirstOrDefault(candidate => candidate.StationId == stationId) is not { } measurement)
        {
            _log.RecordMissingMeasurement(stationId);
            return null;
        }

        var age = now - measurement.Time;
        if (age > MeasurementAgeLimit)
        {
            _log.RecordStaleMeasurement(stationId, (int)age.TotalMinutes);
            return null;
        }

        return measurement.RaiseToDetectedRain(_settings.DetectedRainMillimetres);
    }
}
