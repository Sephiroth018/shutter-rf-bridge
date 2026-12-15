using Microsoft.AspNetCore.Http;

namespace ShutterRfBridge.Tests.TestSupport;

internal static class HttpResponseExtensions
{
    /// <summary>Reads the body of a response from <see cref="BridgeApplication" /> as text.</summary>
    public static async Task<string> ReadBody(this HttpResponse response)
    {
        using var reader = new StreamReader(response.Body);
        return await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
    }
}
