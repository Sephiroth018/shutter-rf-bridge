namespace ShutterRfBridge.Weather;

/// <summary>
///     The rain's log entries: each amount at debug level, since the CCU asks every 15 minutes; missing rain data, an
///     answer from the cached nowcast and a nowcast fetch slower than <see cref="NowcastCache.WaitLimit" /> as a
///     warning every time; an invalid location at the level its caller gives.
/// </summary>
public partial class RainReportLog
{
    private readonly ILogger<RainReportLog> _logger;

    public RainReportLog(ILogger<RainReportLog> logger)
    {
        _logger = logger;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Rain: {Millimetres} mm")]
    public partial void RecordAmount(double millimetres);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No rain data: {Reason}")]
    public partial void RecordUnknown(string reason);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Rain from the cached nowcast run, {AgeMinutes} min old: {Reason}")]
    public partial void RecordCachedNowcast(int ageMinutes, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nowcast fetch took {Seconds} s")]
    public partial void RecordSlowFetch(int seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nowcast fetch failed after {Seconds} s: {Reason}")]
    public partial void RecordFailedSlowFetch(int seconds, string reason);

    [LoggerMessage(Message = "No rain data, invalid location: {Problem}")]
    public partial void RecordInvalidLocation(LogLevel level, string problem);
}
