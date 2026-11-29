using System.Net;
using System.Text.Json;
using NSubstitute;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Weather;

public sealed class NowcastClientTests : IDisposable
{
    private static readonly DateTimeOffset StepTime = NowcastResponseBuilder.CurrentStepTime;
    private static readonly Coordinates Location = new(47.5, 13.25);

    private readonly NowcastClient _client;
    private readonly SubstitutableHttpMessageHandler _handler = Substitute.For<SubstitutableHttpMessageHandler>();
    private readonly HttpClient _httpClient;

    public NowcastClientTests()
    {
        _httpClient = new HttpClient(_handler);
        _client = NowcastClientFactory.Create(_httpClient);
    }

    public static TheoryData<Exception, string> DocumentedFailures => new()
    {
        { new HttpRequestException(), "request failed: " },
        { new HttpIOException(HttpRequestError.ResponseEnded), "request failed: " },
        { new TaskCanceledException(), "timed out" },
        { new JsonException(), "unreadable response: " }
    };

    public void Dispose()
    {
        _httpClient.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task GetLatestRunAsync_AnyCoordinates_RequestsTheWholeRunThere()
    {
        Uri? requested = null;
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime, 0).Build(),
            request => requested = request.RequestUri);

        await GetLatestRunAsync();

        Assert.Equal(
            "https://dataset.api.hub.geosphere.at/v1/timeseries/forecast/nowcast-v1-15min-1km?parameters=rr&lat_lon=47.5,13.25",
            requested?.AbsoluteUri);
    }

    [Fact]
    public async Task GetLatestRunAsync_ConsecutiveSteps_ReturnsTheRunWithEachStepsMillimetres()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder()
            .WithStep(StepTime, 0.1)
            .WithStep(StepTime.AddMinutes(15), null)
            .WithStep(StepTime.AddMinutes(30), 0.3)
            .Build());

        var nowcast = await GetLatestRunAsync();

        Assert.Equal((NowcastResponseBuilder.DefaultReferenceTime, StepTime),
            (nowcast.ReferenceTime, nowcast.FirstStepTime));
        Assert.Equal([0.1, null, 0.3], nowcast.Millimetres);
    }

    [Fact]
    public async Task GetLatestRunAsync_NoSteps_ThrowsJsonException()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().Build());

        await Assert.ThrowsAsync<JsonException>(GetLatestRunAsync);
    }

    [Fact]
    public async Task GetLatestRunAsync_MissingStep_ThrowsJsonException()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder()
            .WithStep(StepTime, 0.1)
            .WithStep(StepTime.AddMinutes(30), 0.1)
            .Build());

        await Assert.ThrowsAsync<JsonException>(GetLatestRunAsync);
    }

    [Fact]
    public async Task GetLatestRunAsync_StepBetweenStepTimes_ThrowsJsonException()
    {
        _handler.Respond(HttpStatusCode.OK, new NowcastResponseBuilder().WithStep(StepTime.AddMinutes(5), 0.1).Build());

        await Assert.ThrowsAsync<JsonException>(GetLatestRunAsync);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task GetLatestRunAsync_UnsuccessfulStatus_ThrowsHttpRequestException(HttpStatusCode status)
    {
        _handler.Respond(status, """{"detail":"Requested point is outside of dataset bounds!"}""");

        await Assert.ThrowsAsync<HttpRequestException>(GetLatestRunAsync);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"timestamps":[],"features":[]}""")]
    [InlineData("""{"reference_time":"2026-11-23T18:15+00:00","timestamps":[],"features":[null]}""")]
    public async Task GetLatestRunAsync_NotANowcast_ThrowsJsonException(string json)
    {
        _handler.Respond(HttpStatusCode.OK, json);

        await Assert.ThrowsAnyAsync<JsonException>(GetLatestRunAsync);
    }

    [Fact]
    public async Task GetLatestRunAsync_TwoPoints_ThrowsJsonException()
    {
        _handler.Respond(HttpStatusCode.OK,
            new NowcastResponseBuilder().WithStep(StepTime, 0).WithFeatureCount(2).Build());

        await Assert.ThrowsAsync<JsonException>(GetLatestRunAsync);
    }

    [Fact]
    public async Task GetLatestRunAsync_MoreValuesThanTimestamps_ThrowsJsonException()
    {
        _handler.Respond(HttpStatusCode.OK, """
                                            {"reference_time":"2026-11-23T18:15+00:00","timestamps":[],
                                             "features":[{"properties":{"parameters":{"rr":{"data":[0.0]}}}}]}
                                            """);

        await Assert.ThrowsAsync<JsonException>(GetLatestRunAsync);
    }

    [Theory]
    [MemberData(nameof(DocumentedFailures))]
    public void DescribeFailure_DocumentedFailure_StartsWithItsReason(Exception exception, string reasonStart)
    {
        var reason = NowcastClient.DescribeFailure(exception);

        Assert.StartsWith(reasonStart, reason, StringComparison.Ordinal);
    }

    [Fact]
    public void DescribeFailure_OtherException_ReturnsNull()
    {
        var reason = NowcastClient.DescribeFailure(new InvalidOperationException());

        Assert.Null(reason);
    }

    private Task<Nowcast> GetLatestRunAsync() =>
        _client.GetLatestRunAsync(Location, TestContext.Current.CancellationToken);
}
