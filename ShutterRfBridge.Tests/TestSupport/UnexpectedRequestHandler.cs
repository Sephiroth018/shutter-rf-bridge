namespace ShutterRfBridge.Tests.TestSupport;

/// <summary>
///     Throws on every request, naming its address. Not an <see cref="HttpRequestException" />, which the service would
///     take for a failed request and answer without.
/// </summary>
internal sealed class UnexpectedRequestHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException($"No substitute for the request to {request.RequestUri}");
}
