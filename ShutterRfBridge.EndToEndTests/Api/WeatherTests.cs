using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Time.Testing;
using ShutterRfBridge.EndToEndTests.TestSupport;
using ShutterRfBridge.Tests.Common;

namespace ShutterRfBridge.EndToEndTests.Api;

/// <summary>
///     The rain over real HTTP, from a local server with answers recorded from GeoSphere's API. Only what the tests
///     with a substituted handler can't show.
/// </summary>
public sealed class WeatherTests : IAsyncLifetime
{
    private const string NowcastPath = "/v1/timeseries/forecast/nowcast-v1-15min-1km";
    private const string StationPath = "/v1/station/current/tawes-v1-10min";

    // Recorded at 16:54 UTC for the town centre of Milevsko; the run's reference time is 16:30.
    private const string RainRecording = "nowcast-rain.json";

    // In the 17:45 step: it and the next two have 0.06, 0.06 and 0.05 mm, the steps before them 0.07 mm.
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 17, 50, 0, TimeSpan.Zero);

    private readonly EndToEndTestApplication _application;
    private readonly GeoSphereServer _server = new();
    private readonly FakeTimeProvider _timeProvider = new(Now);

    public WeatherTests()
    {
        _application = new EndToEndTestApplication(_server);
        _application.ReplaceService<TimeProvider>(_timeProvider);
    }

    public async ValueTask InitializeAsync()
    {
        await _server.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _application.DisposeAsync();
        await _server.DisposeAsync();
    }

    [Fact]
    public async Task Rain_RecordedNowcast_ReturnsTheHeaviestStepsAmount()
    {
        SetLocation("49.451", "14.36");
        _server.Respond(NowcastPath, HttpStatusCode.OK, ReadRecording(RainRecording));

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal("0.06", await response.ReadBody());
    }

    [Fact]
    public async Task Rain_RecordedRejection_ReturnsUnknownAndLogsGeoSpheresReason()
    {
        SetLocation("0", "0");
        _server.Respond(NowcastPath, HttpStatusCode.BadRequest, ReadRecording("nowcast-outside-dataset.json"));

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal(StatusCodes.Status200OK, response.StatusCode);
        Assert.Equal("unknown", await response.ReadBody());
        Assert.EndsWith(": Requested point 0.0,0.0 is outside of dataset bounds!", ReadRainWarning(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rain_BodyBreaksOff_ReturnsUnknownAndLogsTheFailedRequest()
    {
        SetLocation("49.451", "14.36");
        _server.BreakOff(NowcastPath, ReadRecording(RainRecording));

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal("unknown", await response.ReadBody());
        var warning = ReadRainWarning();
        Assert.Contains(" No rain data from the nowcast: request failed: ", warning, StringComparison.Ordinal);
        // Rules out the server's 404 for a wrong path, which is a failed request too.
        Assert.DoesNotContain("status code", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rain_RecordedWetStationAndDryNowcast_ReturnsTheStationsAmount()
    {
        // Recorded on 2026-12-18: at 07:17 UTC the nowcast for the town centre of Bregenz, without rain, and at 07:21
        // the stations Kornat with 0.2 mm, Bregenz with none, and Söll, whose measurement is the one before theirs.
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 18, 7, 22, 0, TimeSpan.Zero));
        SetLocation("47.503", "9.747");
        SetStations("11086", "11101", "11069");
        _server.Respond(NowcastPath, HttpStatusCode.OK, ReadRecording("nowcast-dry.json"));
        _server.Respond(StationPath, HttpStatusCode.OK, ReadRecording("stations-rain.json"));

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal("0.2", await response.ReadBody());
    }

    [Fact]
    public async Task Rain_RecordedUnknownStationId_ReturnsTheNowcastsAmountAndLogsGeoSpheresReason()
    {
        SetLocation("49.451", "14.36");
        SetStations("99999");
        _server.Respond(NowcastPath, HttpStatusCode.OK, ReadRecording(RainRecording));
        // Recorded on 2026-12-18 at 07:17 UTC for a made-up ID.
        _server.Respond(StationPath, HttpStatusCode.BadRequest, ReadRecording("stations-unknown-id.json"));

        var response = await _application.GetAsync("/weather/rain");

        Assert.Equal("0.06", await response.ReadBody());
        Assert.EndsWith(": Station ids {'99999'} are not allowed", ReadRainWarning(), StringComparison.Ordinal);
    }

    private string ReadRainWarning() =>
        Assert.Single(_application.ReadLog(),
            line => line.Contains(" WARN RainReportLog ", StringComparison.Ordinal));

    private static byte[] ReadRecording(string fileName) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Recordings", fileName));

    private void SetLocation(string latitude, string longitude)
    {
        _application.SetSetting("Weather:Location:Latitude", latitude);
        _application.SetSetting("Weather:Location:Longitude", longitude);
    }

    private void SetStations(params string[] stationIds)
    {
        foreach (var (index, stationId) in stationIds.Index())
        {
            _application.SetSetting($"Weather:Stations:{index}", stationId);
        }
    }
}
