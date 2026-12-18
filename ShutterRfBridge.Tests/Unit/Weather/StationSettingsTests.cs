using System.Text;
using Microsoft.Extensions.Configuration;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Weather;

public sealed class StationSettingsTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"Weather":{"Stations":[]}}""")]
    [InlineData("""{"Weather":{"Stations":""}}""")]
    public void Read_NoStationsOrDetectedRain_ReturnsNoStationsAndTheDefaultWithoutProblem(string json)
    {
        var settings = ReadJson(json);

        AssertSettings(settings, [], 0.01, []);
    }

    [Fact]
    public void Read_StationIds_ReturnsThemInOrder()
    {
        var settings = ReadJson("""{"Weather":{"Stations":["11035","5904"]}}""");

        AssertSettings(settings, ["11035", "5904"], 0.01, []);
    }

    [Fact]
    public void Read_StationListedTwice_ReturnsItOnce()
    {
        var settings = ReadJson("""{"Weather":{"Stations":["11035","5904","11035"]}}""");

        AssertSettings(settings, ["11035", "5904"], 0.01, []);
    }

    [Theory]
    [InlineData("[\"11035\",\"abc\"]", "Weather:Stations off, not a station ID: Weather:Stations:1 \"abc\"")]
    [InlineData("[\"\",\"11035\"]", "Weather:Stations off, not a station ID: Weather:Stations:0 \"\"")]
    [InlineData("[\"-1\",\"1.5\"]",
        "Weather:Stations off, not a station ID: Weather:Stations:0 \"-1\", Weather:Stations:1 \"1.5\"")]
    [InlineData("[{\"Id\":\"11035\"}]", "Weather:Stations off, not a station ID: Weather:Stations:0 \"\"")]
    [InlineData("\"11035\"", "Weather:Stations off, not a list: \"11035\"")]
    public void Read_InvalidStations_ReturnsNoStationsAndTheProblem(string stations, string problem)
    {
        var settings = ReadWeatherSetting("Stations", stations);

        AssertSettings(settings, [], 0.01, [problem]);
    }

    [Theory]
    [InlineData("0.05", 0.05)]
    [InlineData("\"0.2\"", 0.2)]
    [InlineData("1e-3", 0.001)]
    public void Read_DetectedRainAboveZero_ReturnsIt(string detectedRain, double expected)
    {
        var settings = ReadWeatherSetting("DetectedRainMillimetres", detectedRain);

        AssertSettings(settings, [], expected, []);
    }

    [Theory]
    [InlineData("0", "0")]
    [InlineData("-0.1", "-0.1")]
    [InlineData("\"\"", "")]
    [InlineData("\"0,05\"", "0,05")]
    [InlineData("\"NaN\"", "NaN")]
    [InlineData("\"Infinity\"", "Infinity")]
    [InlineData("{\"Value\":0.05}", "")]
    [InlineData("[0.05]", "")]
    public void Read_InvalidDetectedRain_ReturnsTheDefaultAndTheProblem(string detectedRain, string text)
    {
        var settings = ReadWeatherSetting("DetectedRainMillimetres", detectedRain);

        AssertSettings(settings, [], 0.01,
            [$"Weather:DetectedRainMillimetres \"{text}\" not a number above 0, 0.01 used"]);
    }

    // Read from JSON, as the settings files are, since its provider decides how empty lists and nulls arrive.
    private static StationSettings ReadJson(string json) =>
        StationSettings.Read(new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build());

    // Reads the Weather section with the one setting, written as the JSON text given.
    private static StationSettings ReadWeatherSetting(string name, string json) =>
        ReadJson("{\"Weather\":{\"" + name + "\":" + json + "}}");

    // Member by member: the record's own equality compares the lists by reference.
    private static void AssertSettings(
        StationSettings settings,
        string[] stationIds,
        double detectedRainMillimetres,
        string[] problems)
    {
        Assert.Equal(stationIds, settings.StationIds);
        Assert.Equal(detectedRainMillimetres, settings.DetectedRainMillimetres);
        Assert.Equal(problems, settings.Problems);
    }
}
