using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Weather;

public sealed class RainReporterTests : IDisposable
{
    private const string StationId = "11035";
    private static readonly DateTimeOffset StepTime = NowcastResponseBuilder.CurrentStepTime;
    private static readonly Coordinates Coordinates = new(47.5, 13.25);

    private static readonly StationSettings NoStations =
        new([], StationSettings.DefaultDetectedRainMillimetres, []);

    private static readonly StationSettings OneStation = NoStations with { StationIds = [StationId] };

    private readonly GeoSphereSubstitute _geoSphere;
    private readonly SubstitutableHttpMessageHandler _handler;
    private readonly RainReportLog _log;
    private readonly FakeLogger<RainReportLog> _logger = new();
    private readonly SubstitutableHttpMessageHandler _stationHandler;
    private readonly FakeTimeProvider _timeProvider = new(StepTime);

    public RainReporterTests()
    {
        _log = new RainReportLog(_logger);
        _geoSphere = new GeoSphereSubstitute(_timeProvider, _log);
        _handler = _geoSphere.NowcastHandler;
        _stationHandler = _geoSphere.StationHandler;
    }

    public void Dispose()
    {
        _geoSphere.Dispose();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(14)]
    [InlineData(14.999)]
    public async Task ReportAsync_TimeWithinTheStep_ReturnsThatStepsMillimetres(double minutesIntoStep)
    {
        _timeProvider.SetUtcNow(StepTime.AddMinutes(minutesIntoStep));
        RespondWithNowcast(0.3);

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
        RespondWithNowcast(0.3);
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
        _stationHandler.Fail(new TaskCanceledException());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateReporter(OneStation).ReportAsync(Coordinates, cancellation.Token));

        Assert.Equal(0, _logger.Collector.Count);
    }

    [Theory]
    [InlineData(0.2, 0.3, 0.3)]
    [InlineData(0.4, 0.3, 0.4)]
    public async Task ReportAsync_StationAndNowcast_ReturnsTheHeaviest(
        double nowcastMillimetres,
        double stationMillimetres,
        double expected)
    {
        RespondWithNowcast(nowcastMillimetres);
        RespondWithStationRain(stationMillimetres);

        var millimetres = await ReportAsync(OneStation);

        Assert.Equal(expected, millimetres);
    }

    [Fact]
    public async Task ReportAsync_StationsFailed_ReturnsTheNowcast()
    {
        RespondWithNowcast(0.3);
        _stationHandler.Fail(new HttpRequestException("Connection refused"));

        var millimetres = await ReportAsync(OneStation);

        Assert.Equal(0.3, millimetres);
    }

    [Fact]
    public async Task ReportAsync_NowcastFailed_ReturnsTheStationsRainAndLogsTheReason()
    {
        _handler.Fail(new HttpRequestException("Connection refused"));
        RespondWithStationRain(0.3);

        var millimetres = await ReportAsync(OneStation);

        Assert.Equal(0.3, millimetres);
        Assert.Equal("No rain data from the nowcast: request failed: Connection refused", LatestWarning());
    }

    [Fact]
    public async Task ReportAsync_NowcastAndStationsFailed_ReturnsUnknownAndLogsBoth()
    {
        _handler.Fail(new HttpRequestException("Connection refused"));
        _stationHandler.Fail(new HttpRequestException("Connection refused"));

        var millimetres = await ReportAsync(OneStation);

        Assert.Null(millimetres);
        Assert.Equal(
            [
                "No rain data from the nowcast: request failed: Connection refused",
                "No rain data from the stations: request failed: Connection refused"
            ],
            _logger.Collector.GetSnapshot().Select(record => record.Message).Order(StringComparer.Ordinal));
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
        new(_geoSphere.NowcastCache,
            new StationRainReporter(_geoSphere.StationClient, stationSettings, _timeProvider, _log), _timeProvider,
            _log);

    // Answers the nowcast request with a run of the current step alone.
    private void RespondWithNowcast(double millimetres)
    {
        _handler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(StepTime, millimetres).Build());
    }

    // Answers the station request with a current measurement of the one station.
    private void RespondWithStationRain(double millimetres)
    {
        _stationHandler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(StepTime.AddMinutes(-10))
            .WithStation(StationId, [millimetres], [10])
            .Build());
    }

    private string LatestWarning() =>
        _logger.Collector.GetSnapshot().Last(record => record.Level == LogLevel.Warning).Message;

    private Task<double?> ReportAsync(StationSettings stationSettings) =>
        CreateReporter(stationSettings).ReportAsync(Coordinates, TestContext.Current.CancellationToken);

    private Task<double?> ReportAsync() => ReportAsync(NoStations);
}
