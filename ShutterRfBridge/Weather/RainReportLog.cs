namespace ShutterRfBridge.Weather;

/// <summary>
///     The rain's log entries. Each amount is at debug level, since the CCU asks every 15 minutes; every entry about
///     missing or late rain data is a warning, each time.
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "No rain data from the nowcast: {Reason}")]
    public partial void RecordNoNowcastRain(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No rain data from the stations: {Reason}")]
    public partial void RecordNoStationRain(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No rain data from station {StationId}")]
    public partial void RecordMissingMeasurement(string stationId);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "No rain data from station {StationId}: measurement {AgeMinutes} min old")]
    public partial void RecordStaleMeasurement(string stationId, int ageMinutes);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Rain from the cached nowcast run, {AgeMinutes} min old: {Reason}")]
    public partial void RecordCachedNowcast(int ageMinutes, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nowcast fetch took {Seconds} s")]
    public partial void RecordSlowFetch(int seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nowcast fetch failed after {Seconds} s: {Reason}")]
    public partial void RecordFailedSlowFetch(int seconds, string reason);

    [LoggerMessage(Message = "No rain data, invalid location: {Problem}")]
    public partial void RecordInvalidLocation(LogLevel level, string problem);

    [LoggerMessage(Level = LogLevel.Error, Message = "Invalid station setting: {Problem}")]
    public partial void RecordInvalidStationSetting(string problem);
}
