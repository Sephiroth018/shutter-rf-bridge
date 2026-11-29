using System.Text.Json;

namespace ShutterRfBridge.Weather;

/// <summary>
///     GeoSphere's timeseries response, as far as the <c>rr</c> parameter needs it. Its member names follow the JSON's
///     keys through <see cref="JsonNamingPolicy.SnakeCaseLower" />.
/// </summary>
internal sealed record NowcastResponse(
    DateTimeOffset ReferenceTime,
    IReadOnlyList<DateTimeOffset> Timestamps,
    IReadOnlyList<NowcastResponse.Feature> Features)
{
    /// <summary>The run with its values for each of its steps.</summary>
    /// <exception cref="JsonException">The response isn't one point with consecutive steps.</exception>
    public Nowcast ToNowcast()
    {
        // Not null: RespectNullableAnnotations doesn't reach a list's elements.
        if (Features is not [{ } feature])
        {
            throw new JsonException($"The nowcast response has {Features.Count} features instead of one point.");
        }

        var amounts = feature.Properties.Parameters.Rr.Data;
        if (amounts.Count != Timestamps.Count)
        {
            throw new JsonException(
                $"The nowcast response has {amounts.Count} values for {Timestamps.Count} timestamps.");
        }

        if (Timestamps is not [var firstStepTime, ..])
        {
            throw new JsonException("The nowcast response has no steps.");
        }

        if (Nowcast.StepTimeAt(firstStepTime) != firstStepTime
            || Timestamps.Zip(Timestamps.Skip(1)).Any(pair => pair.Second - pair.First != Nowcast.StepLength))
        {
            throw new JsonException(
                $"The nowcast response's steps at {string.Join(", ", Timestamps.Select(time => $"{time:u}"))} aren't consecutive steps.");
        }

        return new Nowcast(ReferenceTime, firstStepTime, amounts);
    }

    internal sealed record Feature(FeatureProperties Properties);

    internal sealed record FeatureProperties(ParameterSet Parameters);

    internal sealed record ParameterSet(Parameter Rr);

    internal sealed record Parameter(IReadOnlyList<double?> Data);
}
