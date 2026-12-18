namespace ShutterRfBridge.Weather;

/// <summary>
///     A weather station's latest rain measurement: the end of its 10-minute interval, the millimetres its gauge
///     collected and the minutes its rain detector was active in it. Either is <see langword="null" /> when the station
///     reported no value for it in that interval.
/// </summary>
public record RainMeasurement(string StationId, DateTimeOffset Time, double? Millimetres, double? DetectorMinutes)
{
    /// <summary>
    ///     The gauge's millimetres, 0 without a value, raised to <paramref name="detectedRainMillimetres" /> when the
    ///     detector was active.
    /// </summary>
    public double RaiseToDetectedRain(double detectedRainMillimetres)
    {
        // In steady drizzle a station reads RR 0.0 with RRM 10: the gauge stays below its resolution of 0.1 mm
        // (confirmed in the running API). Any detector minute counts: shutters closing early cost less than late.
        var millimetres = Millimetres ?? 0;
        return DetectorMinutes > 0 ? Math.Max(millimetres, detectedRainMillimetres) : millimetres;
    }
}
