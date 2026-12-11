using System.Globalization;

namespace ShutterRfBridge.Weather;

/// <summary>
///     The weather stations whose measured rain counts, from the <see cref="StationsKey" /> setting, and what a station
///     counts as while its rain detector is active but its gauge reads less, from <see cref="DetectedRainKey" />, with
///     the problems found in them. Read once, so that an invalid value never stops the shutters: invalid stations switch
///     the stations off, and an invalid detected-rain value falls back to <see cref="DefaultDetectedRainMillimetres" />.
/// </summary>
public record StationSettings(
    IReadOnlyList<string> StationIds,
    double DetectedRainMillimetres,
    IReadOnlyList<string> Problems)
{
    public const string StationsKey = "Weather:Stations";
    public const string DetectedRainKey = "Weather:DetectedRainMillimetres";

    /// <summary>The detected-rain value when none is set: above 0, below the gauge's resolution of 0.1 mm.</summary>
    public const double DefaultDetectedRainMillimetres = 0.01;

    internal static StationSettings Read(IConfiguration configuration)
    {
        List<string> problems = [];
        var stationIds = ReadStationIds(configuration.GetSection(StationsKey), problems);
        var detectedRainMillimetres = ReadDetectedRainMillimetres(configuration.GetSection(DetectedRainKey), problems);
        return new StationSettings(stationIds, detectedRainMillimetres, problems);
    }

    private static List<string> ReadStationIds(IConfigurationSection section, List<string> problems)
    {
        // A list has no value of its own, and an empty list reads as an empty value.
        if (!string.IsNullOrEmpty(section.Value))
        {
            problems.Add($"{StationsKey} off, not a list: \"{section.Value}\"");
            return [];
        }

        List<string> stationIds = [];
        List<string> invalidEntries = [];
        foreach (var entry in section.GetChildren())
        {
            if (entry.Value is { Length: > 0 } stationId && stationId.All(char.IsAsciiDigit))
            {
                stationIds.Add(stationId);
            }
            else
            {
                invalidEntries.Add($"{entry.Path} \"{entry.Value}\"");
            }
        }

        if (invalidEntries.Count > 0)
        {
            problems.Add($"{StationsKey} off, not a station ID: {string.Join(", ", invalidEntries)}");
            return [];
        }

        // A station listed twice would be requested and logged twice.
        return [.. stationIds.Distinct()];
    }

    private static double ReadDetectedRainMillimetres(IConfigurationSection section, List<string> problems)
    {
        // Missing, it has neither a value nor entries; written as an object or a list, it has entries only.
        if (section.Value is null && !section.GetChildren().Any())
        {
            return DefaultDetectedRainMillimetres;
        }

        if (double.TryParse(section.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var millimetres)
            && double.IsFinite(millimetres) && millimetres > 0)
        {
            return millimetres;
        }

        problems.Add(string.Create(CultureInfo.InvariantCulture,
            $"{DetectedRainKey} \"{section.Value}\" not a number above 0, {DefaultDetectedRainMillimetres} used"));
        return DefaultDetectedRainMillimetres;
    }
}
