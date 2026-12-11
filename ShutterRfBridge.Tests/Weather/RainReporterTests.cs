using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Weather;

public sealed class RainReporterTests : IDisposable
{
    private const string StationId = "11035";
    private const string OtherStationId = "11036";
    private static readonly DateTimeOffset StepTime = NowcastResponseBuilder.CurrentStepTime;
    private static readonly Coordinates Coordinates = new(47.5, 13.25);

    private static readonly StationSettings NoStations =
        new([], StationSettings.DefaultDetectedRainMillimetres, []);

    private static readonly StationSettings TwoStations =
        new([StationId, OtherStationId], StationSettings.DefaultDetectedRainMillimetres, []);

    private readonly NowcastCache _cache;
    private readonly SubstitutableHttpMessageHandler _handler = Substitute.For<SubstitutableHttpMessageHandler>();
    private readonly HttpClient _httpClient;
    private readonly RainReportLog _log;
    private readonly FakeLogger<RainReportLog> _logger = new();

    private readonly SubstitutableHttpMessageHandler _stationHandler =
        Substitute.For<SubstitutableHttpMessageHandler>();

    private readonly HttpClient _stationHttpClient;
    private readonly FakeTimeProvider _timeProvider = new(StepTime);
    private RainReporter _reporter;

    public RainReporterTests()
    {
        _httpClient = new HttpClient(_handler);
        _stationHttpClient = new HttpClient(_stationHandler);
        _log = new RainReportLog(_logger);
        _cache = new NowcastCache(
            new NowcastClient(HttpClientFactorySubstitute.Returning(NowcastClient.HttpClientName, _httpClient)),
            _timeProvider, _log);
        _reporter = CreateReporter(NoStations);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _httpClient.Dispose();
        _handler.Dispose();
        _stationHttpClient.Dispose();
        _stationHandler.Dispose();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(14)]
    [InlineData(14.999)]
    public async Task ReportAsync_TimeWithinTheStep_ReturnsThatStepsMillimetres(double minutesIntoStep)
    {
        _timeProvider.SetUtcNow(StepTime.AddMinutes(minutesIntoStep));
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0.3).Build());

        var millimetres = await ReportAsync();

        Assert.Equal(0.3, millimetres);
    }

    [Fact]
    public async Task ReportAsync_HeavierRainInTheNextHalfHour_ReturnsIt()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder()
            .WithStep(StepTime, 0)
            .WithStep(StepTime.AddMinutes(15), 0.2)
            .WithStep(StepTime.AddMinutes(30), 0.4)
            .Build());

        var millimetres = await ReportAsync();

        Assert.Equal(0.4, millimetres);
    }

    [Fact]
    public async Task ReportAsync_HeavierRainAfterTheNextHalfHour_LeavesItOut()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder()
            .WithStep(StepTime, 0.1)
            .WithStep(StepTime.AddMinutes(15), 0.1)
            .WithStep(StepTime.AddMinutes(30), 0.1)
            .WithStep(StepTime.AddMinutes(45), 0.4)
            .Build());

        var millimetres = await ReportAsync();

        Assert.Equal(0.1, millimetres);
    }

    [Fact]
    public async Task ReportAsync_LaterStepWithoutValue_ReturnsTheHeaviestOfTheOthers()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder()
            .WithStep(StepTime, 0.1)
            .WithStep(StepTime.AddMinutes(15), null)
            .Build());

        var millimetres = await ReportAsync();

        Assert.Equal(0.1, millimetres);
    }

    [Fact]
    public async Task ReportAsync_CurrentStepWithoutValue_ReturnsTheLaterRain()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder()
            .WithStep(StepTime, null)
            .WithStep(StepTime.AddMinutes(15), 0.3)
            .Build());

        var millimetres = await ReportAsync();

        Assert.Equal(0.3, millimetres);
    }

    [Fact]
    public async Task ReportAsync_RunStartingAfterTheCurrentStep_ReturnsTheLaterRain()
    {
        _handler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(StepTime.AddMinutes(15), 0.3).Build());

        var millimetres = await ReportAsync();

        Assert.Equal(0.3, millimetres);
    }

    [Fact]
    public async Task ReportAsync_RunEndingBeforeTheCurrentStep_ReturnsUnknownAndLogsTheStep()
    {
        _handler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(StepTime.AddMinutes(-15), 0.3).Build());

        var millimetres = await ReportAsync();

        Assert.Null(millimetres);
        Assert.Equal("No rain data from the nowcast: no values from 2026-11-23 18:30:00Z",
            _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_NoStepWithValue_ReturnsUnknownAndLogsTheFirstStep()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder()
            .WithStep(StepTime, null)
            .WithStep(StepTime.AddMinutes(15), null)
            .WithStep(StepTime.AddMinutes(30), null)
            .Build());

        var millimetres = await ReportAsync();

        Assert.Null(millimetres);
        Assert.Equal("No rain data from the nowcast: no values from 2026-11-23 18:30:00Z",
            _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_RunNinetyMinutesOld_ReturnsTheMillimetres()
    {
        var now = NowcastResponseBuilder.DefaultReferenceTime.AddMinutes(90);
        _timeProvider.SetUtcNow(now);
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(now, 0.3).Build());

        var millimetres = await ReportAsync();

        Assert.Equal(0.3, millimetres);
    }

    [Fact]
    public async Task ReportAsync_RunOlderThanNinetyMinutes_ReturnsUnknownAndLogsTheRun()
    {
        var now = NowcastResponseBuilder.DefaultReferenceTime.AddMinutes(91);
        _timeProvider.SetUtcNow(now);
        _handler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(Nowcast.StepTimeAt(now), 0.3).Build());

        var millimetres = await ReportAsync();

        Assert.Null(millimetres);
        Assert.Equal("No rain data from the nowcast: stale run from 2026-11-23 18:15:00Z",
            _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_ResponseBrokeOffWithoutCache_ReturnsUnknownAndLogsTheFailure()
    {
        _handler.Fail(new HttpIOException(HttpRequestError.ResponseEnded));

        var millimetres = await ReportAsync();

        Assert.Null(millimetres);
        Assert.StartsWith("No rain data from the nowcast: request failed: ", _logger.LatestRecord.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReportAsync_RequestTimedOutWithoutCache_ReturnsUnknownAndLogsTheTimeout()
    {
        _handler.Fail(new TaskCanceledException());

        var millimetres = await ReportAsync();

        Assert.Null(millimetres);
        Assert.Equal("No rain data from the nowcast: timed out", _logger.LatestRecord.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "", "No rain data from the nowcast: request failed: ")]
    [InlineData(HttpStatusCode.OK, "{", "No rain data from the nowcast: unreadable response: ")]
    public async Task ReportAsync_FailedResponseWithoutCache_ReturnsUnknownAndLogsTheReason(
        HttpStatusCode status,
        string body,
        string logStart)
    {
        _handler.Respond(status, body);

        var millimetres = await ReportAsync();

        Assert.Null(millimetres);
        Assert.StartsWith(logStart, _logger.LatestRecord.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReportAsync_RequestRejectedWithAReasonWithoutCache_LogsGeoSpheresReason()
    {
        _handler.Respond(HttpStatusCode.BadRequest, """{"detail":"Requested point is outside of dataset bounds!"}""");

        await ReportAsync();

        Assert.Equal(
            "No rain data from the nowcast: request failed: Response status code 400 (Bad Request): Requested point is outside of dataset bounds!",
            _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_NoAnswerWithinTheWaitLimitWithoutCache_ReturnsUnknownAndLogsTheWait()
    {
        _handler.Hold();
        var report = ReportAsync();

        _timeProvider.Advance(NowcastCache.WaitLimit);

        Assert.Null(await report);
        Assert.Equal("No rain data from the nowcast: no answer within 15 s", _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_AgainInTheSameStep_AnswersFromTheCache()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0.3).Build());
        await ReportAsync();
        _handler.Fail(new HttpRequestException("Connection refused"));

        var millimetres = await ReportAsync();

        Assert.Equal(0.3, millimetres);
        Assert.Equal(0, _logger.Collector.GetSnapshot().Count(record => record.Level == LogLevel.Warning));
    }

    [Fact]
    public async Task ReportAsync_RefreshFailedWithCache_ReturnsTheCachedRainAndLogsItsAgeAndReason()
    {
        await CacheRunAndMoveToTheNextStep();
        _handler.Fail(new HttpRequestException("Connection refused"));

        var millimetres = await ReportAsync();

        Assert.Equal(0.4, millimetres);
        Assert.Equal("Rain from the cached nowcast run, 30 min old: request failed: Connection refused",
            LatestWarning());
    }

    [Fact]
    public async Task ReportAsync_NoAnswerWithinTheWaitLimitWithCache_ReturnsTheCachedRainAndLogsItsAge()
    {
        await CacheRunAndMoveToTheNextStep();
        _handler.Hold();
        var report = ReportAsync();

        _timeProvider.Advance(NowcastCache.WaitLimit);

        Assert.Equal(0.4, await report);
        Assert.Equal("Rain from the cached nowcast run, 30 min old: no answer within 15 s", LatestWarning());
    }

    [Fact]
    public async Task ReportAsync_RefreshFailedWithCacheOlderThanNinetyMinutes_ReturnsUnknownAndLogsBoth()
    {
        await CacheRunAndMoveToTheNextStep();
        _timeProvider.SetUtcNow(NowcastResponseBuilder.DefaultReferenceTime.AddMinutes(91));
        _handler.Fail(new HttpRequestException("Connection refused"));

        var millimetres = await ReportAsync();

        Assert.Null(millimetres);
        Assert.Equal(
            "No rain data from the nowcast: request failed: Connection refused, and the cached run from 2026-11-23 18:15:00Z is too old",
            _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task ReportAsync_RefreshDoneAfterTheWaitLimit_AnswersTheNextRequestFromIt()
    {
        await CacheRunAndMoveToTheNextStep();
        var response = _handler.Hold();
        var report = ReportAsync();
        _timeProvider.Advance(NowcastCache.WaitLimit);
        await report;
        response.SetResult(SubstitutableHttpMessageHandler.CreateResponse(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(StepTime.AddMinutes(15), 0.8).Build()));

        var millimetres = await ReportAsync();

        Assert.Equal(0.8, millimetres);
        await _handler.ReceivedRequests(2);
    }

    [Fact]
    public async Task ReportAsync_CancelledByTheCaller_ThrowsWithoutLogging()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        _handler.Fail(new TaskCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _reporter.ReportAsync(Coordinates, cancellation.Token));

        Assert.Equal(0, _logger.Collector.Count);
    }

    [Fact]
    public async Task ReportAsync_NoStations_RequestsNoMeasurements()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0.3).Build());

        await ReportAsync();

        await _stationHandler.ReceivedRequests(0);
    }

    [Theory]
    [InlineData(0.2, 0.3, 0.3)]
    [InlineData(0.4, 0.3, 0.4)]
    public async Task ReportAsync_StationsAndNowcast_ReturnsTheHeaviest(
        double nowcastMillimetres,
        double stationMillimetres,
        double expected)
    {
        UseStations(TwoStations);
        _handler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(StepTime, nowcastMillimetres).Build());
        RespondWithMeasurements(StepTime.AddMinutes(-10), (StationId, 0.1, 10),
            (OtherStationId, stationMillimetres, 10));

        var millimetres = await ReportAsync();

        Assert.Equal(expected, millimetres);
    }

    [Theory]
    [InlineData(0.0, 1.0, 0.01)]
    [InlineData(null, 1.0, 0.01)]
    [InlineData(0.2, 1.0, 0.2)]
    [InlineData(0.0, 0.0, 0.0)]
    [InlineData(null, 0.0, 0.0)]
    public async Task ReportAsync_StationMeasurement_ReturnsTheGaugeRaisedToTheDetectedRainWhileTheDetectorIsActive(
        double? gaugeMillimetres,
        double detectorMinutes,
        double expected)
    {
        UseStations(new StationSettings([StationId], StationSettings.DefaultDetectedRainMillimetres, []));
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0).Build());
        RespondWithMeasurements(StepTime.AddMinutes(-10), (StationId, gaugeMillimetres, detectorMinutes));

        var millimetres = await ReportAsync();

        Assert.Equal(expected, millimetres);
    }

    [Fact]
    public async Task ReportAsync_ConfiguredDetectedRain_RaisesTheGaugeToIt()
    {
        UseStations(new StationSettings([StationId], 0.05, []));
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0).Build());
        RespondWithMeasurements(StepTime.AddMinutes(-10), (StationId, 0.0, 3));

        var millimetres = await ReportAsync();

        Assert.Equal(0.05, millimetres);
    }

    [Fact]
    public async Task ReportAsync_MeasurementThirtyMinutesOld_CountsIt()
    {
        UseStations(new StationSettings([StationId], StationSettings.DefaultDetectedRainMillimetres, []));
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0).Build());
        RespondWithMeasurements(StepTime.AddMinutes(-30), (StationId, 0.3, 10));

        var millimetres = await ReportAsync();

        Assert.Equal(0.3, millimetres);
    }

    [Fact]
    public async Task ReportAsync_MeasurementOlderThanThirtyMinutes_LeavesItOutAndLogsItsAge()
    {
        UseStations(new StationSettings([StationId], StationSettings.DefaultDetectedRainMillimetres, []));
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0).Build());
        RespondWithMeasurements(StepTime.AddMinutes(-31), (StationId, 0.3, 10));

        var millimetres = await ReportAsync();

        Assert.Equal(0, millimetres);
        Assert.Equal("No rain data from station 11035: measurement 31 min old", LatestWarning());
    }

    [Fact]
    public async Task ReportAsync_StationMissingFromTheResponse_LeavesItOutAndLogsIt()
    {
        UseStations(TwoStations);
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0).Build());
        RespondWithMeasurements(StepTime.AddMinutes(-10), (StationId, 0.3, 10));

        var millimetres = await ReportAsync();

        Assert.Equal(0.3, millimetres);
        Assert.Equal("No rain data from station 11036", LatestWarning());
    }

    [Fact]
    public async Task ReportAsync_StationsFailed_ReturnsTheNowcastAndLogsTheReason()
    {
        UseStations(TwoStations);
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0.3).Build());
        _stationHandler.Fail(new HttpRequestException("Connection refused"));

        var millimetres = await ReportAsync();

        Assert.Equal(0.3, millimetres);
        Assert.Equal("No rain data from the stations: request failed: Connection refused", LatestWarning());
    }

    [Fact]
    public async Task ReportAsync_NoStationAnswerWithinTheWaitLimit_ReturnsTheNowcastAndLogsTheTimeout()
    {
        UseStations(TwoStations);
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0.3).Build());
        _stationHandler.Hold();
        var report = ReportAsync();

        _timeProvider.Advance(RainReporter.StationWaitLimit);

        Assert.Equal(0.3, await report);
        Assert.Equal("No rain data from the stations: timed out", LatestWarning());
    }

    [Fact]
    public async Task ReportAsync_NowcastFailed_ReturnsTheStationsRainAndLogsTheReason()
    {
        UseStations(TwoStations);
        _handler.Fail(new HttpRequestException("Connection refused"));
        RespondWithMeasurements(StepTime.AddMinutes(-10), (StationId, 0.3, 10), (OtherStationId, 0.0, 0));

        var millimetres = await ReportAsync();

        Assert.Equal(0.3, millimetres);
        Assert.Equal("No rain data from the nowcast: request failed: Connection refused", LatestWarning());
    }

    [Fact]
    public async Task ReportAsync_NowcastAndStationsFailed_ReturnsUnknownAndLogsBoth()
    {
        UseStations(TwoStations);
        _handler.Fail(new HttpRequestException("Connection refused"));
        _stationHandler.Fail(new HttpRequestException("Connection refused"));

        var millimetres = await ReportAsync();

        Assert.Null(millimetres);
        Assert.Equal(
            [
                "No rain data from the nowcast: request failed: Connection refused",
                "No rain data from the stations: request failed: Connection refused"
            ],
            _logger.Collector.GetSnapshot().Select(record => record.Message).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ReportAsync_CancelledByTheCallerWithStations_ThrowsWithoutLogging()
    {
        UseStations(TwoStations);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        _handler.Fail(new TaskCanceledException());
        _stationHandler.Fail(new TaskCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _reporter.ReportAsync(Coordinates, cancellation.Token));

        Assert.Equal(0, _logger.Collector.Count);
    }

    // Caches a run whose heaviest rain in the window of the next step is 0.4 mm, 30 minutes old in that step.
    private async Task CacheRunAndMoveToTheNextStep()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder()
            .WithStep(StepTime, 0.9)
            .WithStep(StepTime.AddMinutes(15), 0.1)
            .WithStep(StepTime.AddMinutes(30), 0.4)
            .Build());
        await ReportAsync();
        _timeProvider.Advance(Nowcast.StepLength);
    }

    private RainReporter CreateReporter(StationSettings stationSettings) =>
        new(_cache,
            new StationMeasurementClient(
                HttpClientFactorySubstitute.Returning(StationMeasurementClient.HttpClientName, _stationHttpClient)),
            stationSettings, _timeProvider, _log);

    private void UseStations(StationSettings stationSettings)
    {
        _reporter = CreateReporter(stationSettings);
    }

    // Answers the station request with one measurement per station at the same time.
    private void RespondWithMeasurements(
        DateTimeOffset time,
        params (string Id, double? Millimetres, double? DetectorMinutes)[] stations)
    {
        var response = new StationMeasurementResponseBuilder().WithTimestamps(time);
        foreach (var station in stations)
        {
            response.WithStation(station.Id, [station.Millimetres], [station.DetectorMinutes]);
        }

        _stationHandler.Respond(HttpStatusCode.OK, response.Build());
    }

    private string LatestWarning() =>
        _logger.Collector.GetSnapshot().Last(record => record.Level == LogLevel.Warning).Message;

    private Task<double?> ReportAsync() => _reporter.ReportAsync(Coordinates, TestContext.Current.CancellationToken);
}
