namespace ShutterRfBridge.Weather;

/// <summary>
///     A weather station's latest rain measurement: the end of its 10-minute interval, the millimetres its gauge
///     collected and the minutes its rain detector was active in it, or <see langword="null" /> when the station
///     reported no detector value for that interval.
/// </summary>
public record RainMeasurement(string StationId, DateTimeOffset Time, double Millimetres, double? DetectorMinutes);
