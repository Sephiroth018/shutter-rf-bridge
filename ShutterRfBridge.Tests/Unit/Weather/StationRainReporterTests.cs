using System.Net;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Weather;

public sealed class StationRainReporterTests : IDisposable
{
    private const string StationId = "11035";
    private const string OtherStationId = "11036";
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 16, 45, 0, TimeSpan.Zero);

    private static readonly StationSettings OneStation =
        new([StationId], StationSettings.DefaultDetectedRainMillimetres, []);

    private static readonly StationSettings TwoStations =
        OneStation with { StationIds = [StationId, OtherStationId] };

    private readonly GeoSphereSubstitute _geoSphere;
    private readonly SubstitutableHttpMessageHandler _handler;
    private readonly RainReportLog _log;
    private readonly FakeLogger<RainReportLog> _logger = new();
    private readonly FakeTimeProvider _timeProvider = new(Now);

    public StationRainReporterTests()
    {
        _log = new RainReportLog(_logger);
        _geoSphere = new GeoSphereSubstitute(_timeProvider, _log);
        _handler = _geoSphere.StationHandler;
    }

    public void Dispose()
    {
        _geoSphere.Dispose();
    }

    [Fact]
    public async Task ReportAsync_NoStations_ReturnsNoValueWithoutARequest()
    {
        var millimetres = await ReportAsync(OneStation with { StationIds = [] });

        Assert.Null(millimetres);
        await _handler.ReceivedRequests(0);
    }

    [Fact]
    public async Task ReportAsync_TwoStations_ReturnsTheHeaviest()
    {
        RespondWithMeasurements(Now.AddMinutes(-10), (StationId, 0.1, 10), (OtherStationId, 0.3, 10));

        var millimetres = await ReportAsync(TwoStations);

        Assert.Equal(0.3, millimetres);
    }

    [Fact]
    public async Task ReportAsync_ConfiguredDetectedRain_RaisesTheGaugeToIt()
    {
        RespondWithMeasurements(Now.AddMinutes(-10), (StationId, 0.0, 3));

        var millimetres = await ReportAsync(OneStation with { DetectedRainMillimetres = 0.05 });

        Assert.Equal(0.05, millimetres);
    }

    [Fact]
    public async Task ReportAsync_MeasurementThirtyMinutesOld_CountsIt()
    {
        RespondWithMeasurements(Now.AddMinutes(-30), (StationId, 0.3, 10));

        var millimetres = await ReportAsync(OneStation);

        Assert.Equal(0.3, millimetres);
    }

    [Fact]
    public async Task ReportAsync_MeasurementOlderThanThirtyMinutes_LeavesItOutAndLogsItsAge()
    {
        RespondWithMeasurements(Now.AddMinutes(-31), (StationId, 0.3, 10));

        var millimetres = await ReportAsync(OneStation);

        Assert.Null(millimetres);
        Assert.Equal("No rain data from station 11035: measurement 31 min old", _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_StationMissingFromTheResponse_LeavesItOutAndLogsIt()
    {
        RespondWithMeasurements(Now.AddMinutes(-10), (StationId, 0.3, 10));

        var millimetres = await ReportAsync(TwoStations);

        Assert.Equal(0.3, millimetres);
        Assert.Equal("No rain data from station 11036", _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_RequestFailed_ReturnsNoValueAndLogsTheReason()
    {
        _handler.Fail(new HttpRequestException("Connection refused"));

        var millimetres = await ReportAsync(TwoStations);

        Assert.Null(millimetres);
        Assert.Equal("No rain data from the stations: request failed: Connection refused",
            _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_NoAnswerWithinTheWaitLimit_ReturnsNoValueAndLogsTheTimeout()
    {
        _handler.Hold();
        var report = ReportAsync(TwoStations);

        _timeProvider.Advance(StationRainReporter.WaitLimit);

        Assert.Null(await report);
        Assert.Equal("No rain data from the stations: timed out", _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_CancelledByTheCaller_ThrowsWithoutLogging()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        _handler.Fail(new TaskCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateReporter(OneStation).ReportAsync(cancellation.Token));

        Assert.Equal(0, _logger.Collector.Count);
    }

    private StationRainReporter CreateReporter(StationSettings settings) =>
        new(_geoSphere.StationClient, settings, _timeProvider, _log);

    // Answers the request with one measurement per station at the same time.
    private void RespondWithMeasurements(
        DateTimeOffset time,
        params (string Id, double? Millimetres, double? DetectorMinutes)[] stations)
    {
        var response = new StationMeasurementResponseBuilder().WithTimestamps(time);
        foreach (var station in stations)
        {
            response.WithStation(station.Id, [station.Millimetres], [station.DetectorMinutes]);
        }

        _handler.Respond(HttpStatusCode.OK, response.Build());
    }

    private Task<double?> ReportAsync(StationSettings settings) =>
        CreateReporter(settings).ReportAsync(TestContext.Current.CancellationToken);
}
