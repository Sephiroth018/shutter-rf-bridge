using System.Text.Json;

namespace ShutterRfBridge.Weather;

/// <summary>
///     GeoSphere's station response, as far as the <c>RR</c> and <c>RRM</c> parameters need it. Its member names
///     follow the JSON's keys, matched case-insensitively.
/// </summary>
internal sealed record StationMeasurementResponse(
    IReadOnlyList<DateTimeOffset> Timestamps,
    IReadOnlyList<StationMeasurementResponse.Feature> Features)
{
    /// <summary>
    ///     Each station's measurement at its latest timestamp with an <c>RR</c> or <c>RRM</c> value; a station without
    ///     one has none.
    /// </summary>
    /// <exception cref="JsonException">A station doesn't have one value per timestamp.</exception>
    public IReadOnlyList<RainMeasurement> ToMeasurements() =>
        [.. Features.Select(ToMeasurement).OfType<RainMeasurement>()];

    private RainMeasurement? ToMeasurement(Feature? feature)
    {
        // Null despite the annotation: RespectNullableAnnotations doesn't reach a list's elements.
        if (feature is null)
        {
            throw new JsonException("The station response has a null feature.");
        }

        var station = feature.Properties.Station;
        var amounts = feature.Properties.Parameters.Rr.Data;
        var detectorMinutes = feature.Properties.Parameters.Rrm.Data;
        if (amounts.Count != Timestamps.Count || detectorMinutes.Count != Timestamps.Count)
        {
            throw new JsonException(
                $"Station {station} has {amounts.Count} RR and {detectorMinutes.Count} RRM values for {Timestamps.Count} timestamps.");
        }

        // The timestamps are the union of all stations' times, so a station's latest value can be at any of them.
        return Enumerable.Range(0, Timestamps.Count)
            .Where(index => amounts[index] is not null || detectorMinutes[index] is not null)
            .Select(index => new RainMeasurement(station, Timestamps[index], amounts[index], detectorMinutes[index]))
            .MaxBy(measurement => measurement.Time);
    }

    internal sealed record Feature(FeatureProperties Properties);

    internal sealed record FeatureProperties(string Station, ParameterSet Parameters);

    internal sealed record ParameterSet(Parameter Rr, Parameter Rrm);

    internal sealed record Parameter(IReadOnlyList<double?> Data);
}
