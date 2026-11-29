using System.Net;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Weather;

public sealed class NowcastCacheTests : IDisposable
{
    private static readonly DateTimeOffset StepTime = NowcastResponseBuilder.CurrentStepTime;
    private static readonly Coordinates Coordinates = new(47.5, 13.25);
    private static readonly string Run = new NowcastResponseBuilder().WithStep(StepTime, 0.3).Build();

    private readonly NowcastCache _cache;
    private readonly SubstitutableHttpMessageHandler _handler = Substitute.For<SubstitutableHttpMessageHandler>();
    private readonly HttpClient _httpClient;
    private readonly FakeLogger<RainReportLog> _logger = new();
    private readonly FakeTimeProvider _timeProvider = new(StepTime);

    public NowcastCacheTests()
    {
        _httpClient = new HttpClient(_handler);
        _cache = new NowcastCache(NowcastClientFactory.Create(_httpClient), _timeProvider,
            new RainReportLog(_logger));
    }

    public void Dispose()
    {
        _cache.Dispose();
        _httpClient.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task GetCurrentAsync_AgainInTheSameStep_FetchesOnce()
    {
        _handler.Respond(HttpStatusCode.OK, Run);
        await _cache.GetCurrentAsync(Coordinates);
        _timeProvider.Advance(TimeSpan.FromMinutes(14));

        var nowcast = await _cache.GetCurrentAsync(Coordinates);

        Assert.Equal([0.3], nowcast.Millimetres);
        await _handler.Received(1).SendRequestAsync(Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCurrentAsync_InTheNextStep_FetchesAgain()
    {
        _handler.Respond(HttpStatusCode.OK, Run);
        await _cache.GetCurrentAsync(Coordinates);
        _timeProvider.Advance(Nowcast.StepLength);

        await _cache.GetCurrentAsync(Coordinates);

        await _handler.Received(2).SendRequestAsync(Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCurrentAsync_WhileARefreshRuns_WaitsForIt()
    {
        var response = _handler.Hold();
        var first = _cache.GetCurrentAsync(Coordinates);

        var second = _cache.GetCurrentAsync(Coordinates);
        response.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Run) });

        Assert.Same(await first, await second);
        await _handler.Received(1).SendRequestAsync(Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetCurrentAsync_AfterAFailedRefresh_FetchesAgain()
    {
        _handler.Fail(new HttpRequestException("Connection refused"));
        await Assert.ThrowsAsync<HttpRequestException>(() => _cache.GetCurrentAsync(Coordinates));
        _handler.Respond(HttpStatusCode.OK, Run);

        var nowcast = await _cache.GetCurrentAsync(Coordinates);

        Assert.Equal([0.3], nowcast.Millimetres);
    }

    [Fact]
    public void Latest_BeforeAnyFetch_IsNull()
    {
        Assert.Null(_cache.Latest);
    }

    [Fact]
    public async Task Latest_AfterAFailedRefresh_IsTheNowcastBefore()
    {
        _handler.Respond(HttpStatusCode.OK, Run);
        var fetched = await _cache.GetCurrentAsync(Coordinates);
        _timeProvider.Advance(Nowcast.StepLength);
        _handler.Fail(new HttpRequestException("Connection refused"));
        await Assert.ThrowsAsync<HttpRequestException>(() => _cache.GetCurrentAsync(Coordinates));

        var latest = _cache.Latest;

        Assert.Same(fetched, latest);
    }

    [Fact]
    public async Task GetCurrentAsync_FetchWithinTheWaitLimit_LogsNothing()
    {
        var response = _handler.Hold();
        var refresh = _cache.GetCurrentAsync(Coordinates);
        _timeProvider.Advance(NowcastCache.WaitLimit);

        response.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Run) });
        await refresh;

        Assert.Equal(0, _logger.Collector.Count);
    }

    [Fact]
    public async Task GetCurrentAsync_FetchPastTheWaitLimit_LogsItsDuration()
    {
        var response = _handler.Hold();
        var refresh = _cache.GetCurrentAsync(Coordinates);
        _timeProvider.Advance(TimeSpan.FromSeconds(20));

        response.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Run) });
        await refresh;

        Assert.Equal("Nowcast fetch took 20 s", _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task GetCurrentAsync_FetchPastTheRefreshTimeout_LogsItAsTimedOut()
    {
        _handler.Hold();
        var refresh = _cache.GetCurrentAsync(Coordinates);

        _timeProvider.Advance(NowcastCache.RefreshTimeout);

        await Assert.ThrowsAsync<TaskCanceledException>(() => refresh);
        Assert.Equal("Nowcast fetch failed after 120 s: timed out", _logger.LatestRecord.Message);
    }

    [Fact]
    public async Task Dispose_WhileARefreshRuns_CancelsItWithoutLogging()
    {
        _handler.Hold();
        var refresh = _cache.GetCurrentAsync(Coordinates);
        _timeProvider.Advance(TimeSpan.FromSeconds(20));

        _cache.Dispose();

        await Assert.ThrowsAsync<TaskCanceledException>(() => refresh);
        Assert.Equal(0, _logger.Collector.Count);
    }
}
