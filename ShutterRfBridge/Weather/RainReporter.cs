namespace ShutterRfBridge.Weather;

/// <summary>
///     Reports the rain at the configured coordinates, now and shortly ahead, from the <see cref="NowcastCache" />, or
///     when its refresh fails or takes too long, from the nowcast cached before; and the rain the configured stations
///     measure now, from the <see cref="StationRainReporter" />. Each source missing data is logged on its own.
/// </summary>
public class RainReporter
{
    // The current step and the next two: the nowcast lags about 30 minutes, and shutters closing early cost less than
    // shutters closing once the rain has begun.
    private const int StepCount = 3;

    // A run comes every 15 minutes, so an older one means several runs are missing; it still covers the steps asked
    // for, since a run reaches 3 hours ahead.
    private static readonly TimeSpan StalenessLimit = TimeSpan.FromMinutes(90);

    private readonly NowcastCache _cache;
    private readonly RainReportLog _log;
    private readonly StationRainReporter _stationReporter;
    private readonly TimeProvider _timeProvider;

    public RainReporter(
        NowcastCache cache,
        StationRainReporter stationReporter,
        TimeProvider timeProvider,
        RainReportLog log)
    {
        _cache = cache;
        _stationReporter = stationReporter;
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
        var stationRain = _stationReporter.ReportAsync(cancellationToken);
        var nowcastRain = ForecastNowcastRainAsync(coordinates, cancellationToken);
        // Max leaves out a source without a value, and is null when neither has one.
        if ((await Task.WhenAll(stationRain, nowcastRain)).Max() is not { } heaviest)
        {
            return null;
        }

        _log.RecordAmount(heaviest);
        return heaviest;
    }

    private async Task<double?> ForecastNowcastRainAsync(Coordinates coordinates, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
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
