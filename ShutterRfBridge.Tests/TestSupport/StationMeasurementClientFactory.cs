using NSubstitute;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.TestSupport;

internal static class StationMeasurementClientFactory
{
    /// <summary>A <see cref="StationMeasurementClient" /> that sends its requests through <paramref name="httpClient" />.</summary>
    public static StationMeasurementClient Create(HttpClient httpClient)
    {
        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient(StationMeasurementClient.HttpClientName).Returns(httpClient);
        return new StationMeasurementClient(httpClientFactory);
    }
}
