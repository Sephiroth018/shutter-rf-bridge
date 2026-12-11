using NSubstitute;

namespace ShutterRfBridge.Tests.TestSupport;

internal static class HttpClientFactorySubstitute
{
    /// <summary>An <see cref="IHttpClientFactory" /> whose client <paramref name="name" /> is <paramref name="httpClient" />.</summary>
    public static IHttpClientFactory Returning(string name, HttpClient httpClient)
    {
        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient(name).Returns(httpClient);
        return httpClientFactory;
    }
}
