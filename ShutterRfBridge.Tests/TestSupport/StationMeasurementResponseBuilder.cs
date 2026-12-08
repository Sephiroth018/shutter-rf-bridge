using System.Globalization;
using System.Text.Json.Nodes;

namespace ShutterRfBridge.Tests.TestSupport;

/// <summary>Builds the JSON of a GeoSphere station response for made-up stations, in the API's own time format.</summary>
internal sealed class StationMeasurementResponseBuilder
{
    private readonly List<JsonNode?> _features = [];
    private readonly List<DateTimeOffset> _timestamps = [];

    /// <summary>Adds the times every station has one value for, in the order given.</summary>
    public StationMeasurementResponseBuilder WithTimestamps(params DateTimeOffset[] times)
    {
        _timestamps.AddRange(times);
        return this;
    }

    /// <summary>Adds a station with its <c>RR</c> and <c>RRM</c> values, one per timestamp.</summary>
    public StationMeasurementResponseBuilder WithStation(
        string id,
        IReadOnlyList<double?> millimetres,
        IReadOnlyList<double?> detectorMinutes)
    {
        _features.Add(new JsonObject
        {
            ["type"] = "Feature",
            ["geometry"] = new JsonObject { ["type"] = "Point", ["coordinates"] = new JsonArray(13.5, 47.5) },
            ["properties"] = new JsonObject
            {
                ["parameters"] = new JsonObject
                {
                    ["RR"] = Parameter("Niederschlag der letzten 10 Minuten", "mm", millimetres),
                    ["RRM"] = Parameter("Niederschlagsmelder der letzten 10 Minuten", "min", detectorMinutes)
                },
                ["station"] = id
            }
        });
        return this;
    }

    public string Build()
    {
        var response = new JsonObject
        {
            ["media_type"] = "application/json",
            ["type"] = "FeatureCollection",
            ["version"] = "v1",
            ["timestamps"] = new JsonArray([.. _timestamps.Select(time => (JsonNode?)Format(time))]),
            ["features"] = new JsonArray([.. _features]),
            ["datapoints"] = 2 * _timestamps.Count * _features.Count
        };
        return response.ToJsonString();
    }

    private static JsonObject Parameter(string name, string unit, IReadOnlyList<double?> values) => new()
    {
        ["name"] = name,
        ["unit"] = unit,
        ["data"] = new JsonArray([.. values.Select(value => (JsonNode?)value)])
    };

    // GeoSphere writes times without seconds, e.g. 2026-12-08T16:40+00:00.
    private static string Format(DateTimeOffset time) =>
        time.ToString("yyyy-MM-ddTHH:mmzzz", CultureInfo.InvariantCulture);
}
