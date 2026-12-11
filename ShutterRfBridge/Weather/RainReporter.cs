namespace ShutterRfBridge.Weather;

/// <summary>
///     Reports the rain at the configured coordinates, now and shortly ahead, from the <see cref="NowcastCache" />;
///     when its refresh fails or takes too long, from the nowcast cached before.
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
    private readonly TimeProvider _timeProvider;

    public RainReporter(NowcastCache cache, TimeProvider timeProvider, RainReportLog log)
    {
        _cache = cache;
        _timeProvider = timeProvider;
        _log = log;
    }

    /// <summary>
    ///     The millimetres of rain at the <paramref name="coordinates" /> in the heaviest of the next 15-minute steps, the
    ///     current one included, or <see langword="null" /> when none of them has a value; the log gets the reason.
    /// </summary>
    public async Task<double?> ReportAsync(Coordinates coordinates, CancellationToken cancellationToken)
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
            return ReportFromCache(now, $"no answer within {NowcastCache.WaitLimit.TotalSeconds} s");
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
                                          && GeoSphereRequest.DescribeFailure(exception) is { } reason)
        {
            return ReportFromCache(now, reason);
        }

        return IsStale(nowcast, now)
            ? ReportUnknown($"stale run from {nowcast.ReferenceTime:u}")
            : Report(nowcast, now);
    }

    private double? ReportFromCache(DateTimeOffset now, string reason)
    {
        if (_cache.Latest is not { } cached)
        {
            return ReportUnknown(reason);
        }

        if (IsStale(cached, now))
        {
            return ReportUnknown($"{reason}, and the cached run from {cached.ReferenceTime:u} is too old");
        }

        _log.RecordCachedNowcast((int)(now - cached.ReferenceTime).TotalMinutes, reason);
        return Report(cached, now);
    }

    private double? Report(Nowcast nowcast, DateTimeOffset now)
    {
        var stepTime = Nowcast.StepTimeAt(now);
        // Max leaves out steps without a value, and is null when none has one.
        if (nowcast.MillimetresFrom(stepTime, StepCount).Max() is not { } heaviest)
        {
            return ReportUnknown($"no values from {stepTime:u}");
        }

        _log.RecordAmount(heaviest);
        return heaviest;
    }

    private static bool IsStale(Nowcast nowcast, DateTimeOffset now) => now - nowcast.ReferenceTime > StalenessLimit;

    private double? ReportUnknown(string reason)
    {
        _log.RecordUnknown(reason);
        return null;
    }
}
