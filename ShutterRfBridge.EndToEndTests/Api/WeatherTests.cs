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

    // Recorded at 16:54 UTC for the town centre of Milevsko; the run's reference time is 16:30.
    private const string RainRecording = "nowcast-rain.json";

    // In the 17:45 step: it and the next two have 0.06, 0.06 and 0.05 mm, the steps before them 0.07 mm.
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 17, 50, 0, TimeSpan.Zero);

    private readonly BridgeApplication _application = new();
    private readonly string _logFile = Path.GetTempFileName();
    private readonly GeoSphereRedirectHandler _redirectHandler;
    private readonly GeoSphereServer _server = new();

    public WeatherTests()
    {
        _redirectHandler = new GeoSphereRedirectHandler(_server);
        _application.ReplaceGeoSphereHandlers(_redirectHandler);
        _application.ReplaceService<TimeProvider>(new FakeTimeProvider(Now));
        _application.KeepNLog();
        // The console target as a file, which the test can read while the service runs.
        _application.SetSetting("NLog:targets:console:type", "File");
        _application.SetSetting("NLog:targets:console:fileName", _logFile);
        _application.SetSetting("NLog:targets:console:keepFileOpen", "false");
    }

    public async ValueTask InitializeAsync()
    {
        await _server.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _application.DisposeAsync();
        _redirectHandler.Dispose();
        await _server.DisposeAsync();
        File.Delete(_logFile);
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
        Assert.Contains(" No rain data: request failed: ", warning, StringComparison.Ordinal);
        // Rules out the server's 404 for a wrong path, which is a failed request too.
        Assert.DoesNotContain("status code", warning, StringComparison.Ordinal);
    }

    private string ReadRainWarning() =>
        Assert.Single(File.ReadLines(_logFile),
            line => line.Contains(" WARN RainReportLog ", StringComparison.Ordinal));

    private static byte[] ReadRecording(string fileName) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Recordings", fileName));

    private void SetLocation(string latitude, string longitude)
    {
        _application.SetSetting("Weather:Location:Latitude", latitude);
        _application.SetSetting("Weather:Location:Longitude", longitude);
    }
}
