namespace ShutterRfBridge.EndToEndTests.TestSupport;

/// <summary>
///     Sends a request meant for GeoSphere to <paramref name="server" /> instead, over real HTTP with its path and
///     query unchanged.
/// </summary>
internal sealed class GeoSphereRedirectHandler(GeoSphereServer server)
    : DelegatingHandler(new SocketsHttpHandler { UseProxy = false })
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Assert.NotNull(request.RequestUri);
        request.RequestUri = new Uri(server.Address, request.RequestUri.PathAndQuery);
        // Returns once the headers are there, before the body is read.
        var response = await base.SendAsync(request, cancellationToken);
        server.ConfirmHeaders(request.RequestUri.AbsolutePath);
        return response;
    }
}
