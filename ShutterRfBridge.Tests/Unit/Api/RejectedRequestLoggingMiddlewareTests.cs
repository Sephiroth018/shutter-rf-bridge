using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using ShutterRfBridge.Api;

namespace ShutterRfBridge.Tests.Unit.Api;

public sealed class RejectedRequestLoggingMiddlewareTests
{
    private readonly FakeLogger<RejectedRequestLoggingMiddleware> _logger = new();

    [Theory]
    [InlineData(StatusCodes.Status400BadRequest)]
    [InlineData(StatusCodes.Status404NotFound)]
    [InlineData(StatusCodes.Status405MethodNotAllowed)]
    public async Task InvokeAsync_ClientError_LogsAWarning(int statusCode)
    {
        var middleware = new RejectedRequestLoggingMiddleware(Answer(statusCode), _logger);

        await middleware.InvokeAsync(new DefaultHttpContext());

        Assert.Equal(LogLevel.Warning, Assert.Single(_logger.Collector.GetSnapshot()).Level);
    }

    [Fact]
    public async Task InvokeAsync_Accepted_LogsNothing()
    {
        var middleware = new RejectedRequestLoggingMiddleware(Answer(StatusCodes.Status202Accepted), _logger);

        await middleware.InvokeAsync(new DefaultHttpContext());

        Assert.Empty(_logger.Collector.GetSnapshot());
    }

    private static RequestDelegate Answer(int statusCode) => context =>
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    };
}
