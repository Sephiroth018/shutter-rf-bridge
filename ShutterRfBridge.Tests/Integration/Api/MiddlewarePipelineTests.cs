using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using ShutterRfBridge.Api;
using ShutterRfBridge.Tests.TestSupport;

namespace ShutterRfBridge.Tests.Integration.Api;

public sealed class MiddlewarePipelineTests : IAsyncDisposable
{
    private readonly IntegrationTestApplication _application = new();

    public async ValueTask DisposeAsync()
    {
        await _application.DisposeAsync();
    }

    [Fact]
    public async Task Request_ClientNotAllowed_Returns403()
    {
        var status = await _application.PostAsync("/shutters/3/stop", IPAddress.Parse("192.0.2.10"));

        Assert.Equal(StatusCodes.Status403Forbidden, status);
    }

    [Fact]
    public async Task Request_UnknownPath_LogsAWarning()
    {
        await _application.PostAsync("/shutters/3/1/20000/1000/0");

        var record = Assert.Single(_application.GetLogRecords<RejectedRequestLoggingMiddleware>());
        Assert.Equal(LogLevel.Warning, record.Level);
    }
}
