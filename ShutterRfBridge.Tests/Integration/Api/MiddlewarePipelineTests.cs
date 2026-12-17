using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using ShutterRfBridge.Api;
using ShutterRfBridge.Tests.Common;

namespace ShutterRfBridge.Tests.Integration.Api;

public sealed class MiddlewarePipelineTests : IAsyncDisposable
{
    private readonly BridgeApplication _application = new();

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
        var logger = new FakeLogger<RejectedRequestLoggingMiddleware>();
        _application.ReplaceService<ILogger<RejectedRequestLoggingMiddleware>>(logger);

        await _application.PostAsync("/shutters/3/1/20000/1000/0");

        Assert.Equal(LogLevel.Warning, Assert.Single(logger.Collector.GetSnapshot()).Level);
    }
}
