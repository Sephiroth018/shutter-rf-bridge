namespace ShutterRfBridge.Weather;

/// <summary>
///     Reports the rain at the configured coordinates, now and shortly ahead, from the <see cref="NowcastCache" />, or
///     when its refresh fails or takes too long, from the nowcast cached before; and the rain the configured stations
///     measure now, from the <see cref="StationMeasurementClient" />. Each source missing data is logged on its own.
/// </summary>
public class RainReporter
{
    // The current step and the next two: the nowcast lags about 30 minutes, and shutters closing early cost less than
    // shutters closing once the rain has begun.
    private const int StepCount = 3;

    /// <summary>
    ///     How long a request waits for the stations' measurements: the endpoint answers quickly, unlike the
    ///     nowcast's (confirmed in the running API).
    /// </summary>
    public static readonly TimeSpan StationWaitLimit = TimeSpan.FromSeconds(10);

    // A run comes every 15 minutes, so an older one means several runs are missing; it still covers the steps asked
    // for, since a run reaches 3 hours ahead.
    private static readonly TimeSpan StalenessLimit = TimeSpan.FromMinutes(90);

    // A measurement comes every 10 minutes, less than 5 minutes after its interval ends (confirmed in the running
    // API), so an older one means several are missing.
    private static readonly TimeSpan MeasurementAgeLimit = TimeSpan.FromMinutes(30);

    private readonly NowcastCache _cache;
    private readonly RainReportLog _log;
    private readonly StationMeasurementClient _stationClient;
    private readonly StationSettings _stationSettings;
    private readonly TimeProvider _timeProvider;

    public RainReporter(
        NowcastCache cache,
        StationMeasurementClient stationClient,
        StationSettings stationSettings,
        TimeProvider timeProvider,
        RainReportLog log)
    {
        _cache = cache;
        _stationClient = stationClient;
        _stationSettings = stationSettings;
        _timeProvider = timeProvider;
        _log = log;
    }

    /// <summary>
    ///     The millimetres of rain in the heaviest of the nowcast's next 15-minute steps at the
    ///     <paramref name="coordinates" />, the current one included, and of every configured station's latest
    ///     10-minute measurement, or <see langword="null" /> when none of them has a value; the log gets the reasons.
    /// </summary>
    public async Task<double?> ReportAsync(Coordinates coordinates, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var stationRain = MeasureStationRainAsync(now, cancellationToken);
        var nowcastRain = ForecastNowcastRainAsync(coordinates, now, cancellationToken);
        // Both awaited, so that a failure of either is observed.
        await Task.WhenAll(stationRain, nowcastRain);

        // Max leaves out the sources without a value, and is null when none has one.
        if ((await stationRain).Append(await nowcastRain).Max() is not { } heaviest)
        {
            return null;
        }

        _log.RecordAmount(heaviest);
        return heaviest;
    }

    private async Task<IReadOnlyList<double?>> MeasureStationRainAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // GeoSphere rejects a request without stations.
        if (_stationSettings.StationIds.Count == 0)
        {
            return [];
        }

        using var timeout = new CancellationTokenSource(StationWaitLimit, _timeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        IReadOnlyList<RainMeasurement> measurements;
        try
        {
            measurements = await _stationClient.GetLatestAsync(_stationSettings.StationIds, cancellation.Token);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
                                          && GeoSphereRequest.DescribeFailure(exception) is { } reason)
        {
            _log.RecordNoStationRain(reason);
            return [];
        }

        return [.. _stationSettings.StationIds.Select(stationId => MeasuredRain(stationId, measurements, now))];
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

        // In steady drizzle a station reads RR 0.0 with RRM 10: the gauge stays below its resolution of 0.1 mm
        // (confirmed in the running API). Any detector minute counts: shutters closing early cost less than late.
        var millimetres = measurement.Millimetres ?? 0;
        return measurement.DetectorMinutes > 0
            ? Math.Max(millimetres, _stationSettings.DetectedRainMillimetres)
            : millimetres;
    }

    private async Task<double?> ForecastNowcastRainAsync(
        Coordinates coordinates,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        Nowcast nowcast;
        try
        {
            nowcast = await _cache.GetCurrentAsync(coordinates)
                .WaitAsync(NowcastCache.WaitLimit, _timeProvider, cancellationToken);
        }
        catch (TimeoutException)
        {
            return ForecastFromCache(now, $"no answer within {NowcastCache.WaitLimit.TotalSeconds} s");
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
                                          && GeoSphereRequest.DescribeFailure(exception) is { } reason)
        {
            return ForecastFromCache(now, reason);
        }

        return IsStale(nowcast, now)
            ? NoNowcastRain($"stale run from {nowcast.ReferenceTime:u}")
            : Forecast(nowcast, now);
    }

    private double? ForecastFromCache(DateTimeOffset now, string reason)
    {
        if (_cache.Latest is not { } cached)
        {
            return NoNowcastRain(reason);
        }

        if (IsStale(cached, now))
        {
            return NoNowcastRain($"{reason}, and the cached run from {cached.ReferenceTime:u} is too old");
        }

        _log.RecordCachedNowcast((int)(now - cached.ReferenceTime).TotalMinutes, reason);
        return Forecast(cached, now);
    }

    private double? Forecast(Nowcast nowcast, DateTimeOffset now)
    {
        var stepTime = Nowcast.StepTimeAt(now);
        // Max leaves out steps without a value, and is null when none has one.
        return nowcast.MillimetresFrom(stepTime, StepCount).Max() ?? NoNowcastRain($"no values from {stepTime:u}");
    }

    private static bool IsStale(Nowcast nowcast, DateTimeOffset now) => now - nowcast.ReferenceTime > StalenessLimit;

    private double? NoNowcastRain(string reason)
    {
        _log.RecordNoNowcastRain(reason);
        return null;
    }
}
