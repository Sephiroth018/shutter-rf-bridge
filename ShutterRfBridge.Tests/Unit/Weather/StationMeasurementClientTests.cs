using System.Net;
using System.Text.Json;
using NSubstitute;
using ShutterRfBridge.Tests.Common;
using ShutterRfBridge.Tests.TestSupport;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Weather;

public sealed class StationMeasurementClientTests : IDisposable
{
    private const string FirstStation = "90001";
    private const string SecondStation = "90002";

    private static readonly DateTimeOffset LatestTime = new(2026, 12, 8, 16, 40, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EarlierTime = LatestTime.AddMinutes(-10);

    private readonly StationMeasurementClient _client;
    private readonly SubstitutableHttpMessageHandler _handler = Substitute.For<SubstitutableHttpMessageHandler>();
    private readonly HttpClient _httpClient;

    public StationMeasurementClientTests()
    {
        _httpClient = new HttpClient(_handler);
        _client = new StationMeasurementClient(
            HttpClientFactorySubstitute.Returning(StationMeasurementClient.HttpClientName, _httpClient));
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _handler.Dispose();
    }

    [Fact]
    public async Task GetLatestAsync_TwoStations_RequestsBothStationsRainAndDetectorMinutes()
    {
        Uri? requested = null;
        _handler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder().Build(),
            request => requested = request.RequestUri);

        await GetLatestAsync(FirstStation, SecondStation);

        Assert.Equal(
            "https://dataset.api.hub.geosphere.at/v1/station/current/tawes-v1-10min?parameters=RR,RRM&station_ids=90001,90002",
            requested?.AbsoluteUri);
    }

    [Fact]
    public async Task GetLatestAsync_StationsPaddedWithNull_ReturnsEachStationsLatestValues()
    {
        _handler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(EarlierTime, LatestTime)
            .WithStation(FirstStation, [null, 0.2], [null, 10])
            .WithStation(SecondStation, [0, null], [3, null])
            .Build());

        var measurements = await GetLatestAsync(FirstStation, SecondStation);

        Assert.Equal(
            [
                new RainMeasurement(FirstStation, LatestTime, 0.2, 10),
                new RainMeasurement(SecondStation, EarlierTime, 0, 3)
            ],
            measurements);
    }

    [Fact]
    public async Task GetLatestAsync_TimestampsOutOfOrder_ReturnsTheLatestTimesValues()
    {
        _handler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(LatestTime, EarlierTime)
            .WithStation(FirstStation, [0.3, 0.1], [10, 5])
            .Build());

        var measurement = Assert.Single(await GetLatestAsync(FirstStation));

        Assert.Equal((FirstStation, LatestTime, 0.3, 10),
            (measurement.StationId, measurement.Time, measurement.Millimetres, measurement.DetectorMinutes));
    }

    [Fact]
    public async Task GetLatestAsync_StationWithoutValues_ReturnsNoMeasurementForIt()
    {
        _handler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(LatestTime)
            .WithStation(FirstStation, [null], [null])
            .WithStation(SecondStation, [0], [0])
            .Build());

        var measurements = await GetLatestAsync(FirstStation, SecondStation);

        Assert.Equal([new RainMeasurement(SecondStation, LatestTime, 0, 0)], measurements);
    }

    [Fact]
    public async Task GetLatestAsync_DetectorWithoutGauge_ReturnsTheMeasurementWithoutMillimetres()
    {
        _handler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(LatestTime)
            .WithStation(FirstStation, [null], [10])
            .Build());

        var measurements = await GetLatestAsync(FirstStation);

        Assert.Equal([new RainMeasurement(FirstStation, LatestTime, null, 10)], measurements);
    }

    [Fact]
    public async Task GetLatestAsync_DetectorReportsAfterTheGauge_ReturnsTheDetectorsLaterValues()
    {
        _handler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(EarlierTime, LatestTime)
            .WithStation(FirstStation, [0.1, null], [10, 4])
            .Build());

        var measurements = await GetLatestAsync(FirstStation);

        Assert.Equal([new RainMeasurement(FirstStation, LatestTime, null, 4)], measurements);
    }

    [Fact]
    public async Task GetLatestAsync_GaugeWithoutDetector_ReturnsTheMeasurementWithoutDetectorMinutes()
    {
        _handler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(LatestTime)
            .WithStation(FirstStation, [0.1], [null])
            .Build());

        var measurements = await GetLatestAsync(FirstStation);

        Assert.Equal([new RainMeasurement(FirstStation, LatestTime, 0.1, null)], measurements);
    }

    [Fact]
    public async Task GetLatestAsync_StationMissingFromTheResponse_ReturnsOnlyTheOthers()
    {
        _handler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(LatestTime)
            .WithStation(SecondStation, [0.1], [10])
            .Build());

        var measurements = await GetLatestAsync(FirstStation, SecondStation);

        Assert.Equal([new RainMeasurement(SecondStation, LatestTime, 0.1, 10)], measurements);
    }

    [Fact]
    public async Task GetLatestAsync_StationWithoutTimestamps_ReturnsNoMeasurement()
    {
        _handler.Respond(HttpStatusCode.OK,
            new StationMeasurementResponseBuilder().WithStation(FirstStation, [], []).Build());

        var measurements = await GetLatestAsync(FirstStation);

        Assert.Empty(measurements);
    }

    [Fact]
    public async Task GetLatestAsync_UnknownStation_ThrowsHttpRequestExceptionWithGeoSpheresReason()
    {
        _handler.Respond(HttpStatusCode.BadRequest, """{"detail":"Station ids {'90001'} are not allowed"}""");

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => GetLatestAsync(FirstStation));

        Assert.Equal(
            "Response status code 400 (Bad Request): Station ids {'90001'} are not allowed",
            exception.Message);
    }

    [Theory]
    [InlineData("<html>Bad Gateway</html>")]
    [InlineData("""{"message":"Bad Gateway"}""")]
    [InlineData("null")]
    public async Task GetLatestAsync_UnsuccessfulStatusWithoutReason_ThrowsHttpRequestExceptionWithTheStatus(
        string body)
    {
        _handler.Respond(HttpStatusCode.BadGateway, body);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => GetLatestAsync(FirstStation));

        Assert.Equal("Response status code 502 (Bad Gateway)", exception.Message);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"features":[]}""")]
    [InlineData("""{"timestamps":[],"features":[null]}""")]
    [InlineData(
        """{"timestamps":[],"features":[{"properties":{"parameters":{"RR":{"data":[]},"RRM":{"data":[]}}}}]}""")]
    [InlineData(
        """{"timestamps":[],"features":[{"properties":{"station":"90001","parameters":{"RR":{"data":[]}}}}]}""")]
    public async Task GetLatestAsync_NotAStationResponse_ThrowsJsonException(string json)
    {
        _handler.Respond(HttpStatusCode.OK, json);

        await Assert.ThrowsAnyAsync<JsonException>(() => GetLatestAsync(FirstStation));
    }

    [Fact]
    public async Task GetLatestAsync_MoreValuesThanTimestamps_ThrowsJsonException()
    {
        _handler.Respond(HttpStatusCode.OK, new StationMeasurementResponseBuilder()
            .WithTimestamps(LatestTime)
            .WithStation(FirstStation, [0, 0], [0, 0])
            .Build());

        await Assert.ThrowsAsync<JsonException>(() => GetLatestAsync(FirstStation));
    }

    private Task<IReadOnlyList<RainMeasurement>> GetLatestAsync(params string[] stationIds) =>
        _client.GetLatestAsync(stationIds, TestContext.Current.CancellationToken);
}
