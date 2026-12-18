using NSubstitute;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.TestSupport;

/// <summary>
///     The service's GeoSphere clients and its <see cref="NowcastCache" />, with substituted handlers in place of
///     GeoSphere.
/// </summary>
internal sealed class GeoSphereSubstitute : IDisposable
{
    private readonly HttpClient _nowcastHttpClient;
    private readonly HttpClient _stationHttpClient;

    public GeoSphereSubstitute(TimeProvider timeProvider, RainReportLog log)
    {
        _nowcastHttpClient = new HttpClient(NowcastHandler);
        _stationHttpClient = new HttpClient(StationHandler);
        NowcastCache = new NowcastCache(
            new NowcastClient(HttpClientFactorySubstitute.Returning(NowcastClient.HttpClientName, _nowcastHttpClient)),
            timeProvider, log);
        StationClient = new StationMeasurementClient(
            HttpClientFactorySubstitute.Returning(StationMeasurementClient.HttpClientName, _stationHttpClient));
    }

    public SubstitutableHttpMessageHandler NowcastHandler { get; } =
        Substitute.For<SubstitutableHttpMessageHandler>();

    public SubstitutableHttpMessageHandler StationHandler { get; } =
        Substitute.For<SubstitutableHttpMessageHandler>();

    public NowcastCache NowcastCache { get; }

    public StationMeasurementClient StationClient { get; }

    public void Dispose()
    {
        NowcastCache.Dispose();
        _nowcastHttpClient.Dispose();
        _stationHttpClient.Dispose();
        NowcastHandler.Dispose();
        StationHandler.Dispose();
    }
}
