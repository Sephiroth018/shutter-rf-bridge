using NSubstitute;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.TestSupport;

internal static class NowcastClientFactory
{
    /// <summary>A <see cref="NowcastClient" /> that sends its requests through <paramref name="httpClient" />.</summary>
    public static NowcastClient Create(HttpClient httpClient)
    {
        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient(NowcastClient.HttpClientName).Returns(httpClient);
        return new NowcastClient(httpClientFactory);
    }
}
