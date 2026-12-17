using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShutterRfBridge.Api;
using ShutterRfBridge.Configuration;

namespace ShutterRfBridge.Tests.Unit.Api;

public sealed class ClientAllowListMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_NoClientAddress_Returns403()
    {
        var status = await InvokeAsync("127.0.0.1", null);

        Assert.Equal(StatusCodes.Status403Forbidden, status);
    }

    [Fact]
    public async Task InvokeAsync_AllowedClientAsIpv4MappedIpv6Address_LetsItThrough()
    {
        var status = await InvokeAsync("127.0.0.1", IPAddress.Loopback.MapToIPv6());

        Assert.Equal(StatusCodes.Status202Accepted, status);
    }

    [Fact]
    public async Task InvokeAsync_AllowedLinkLocalClientWithScopeId_LetsItThrough()
    {
        var status = await InvokeAsync("fe80::1", IPAddress.Parse("fe80::1%2"));

        Assert.Equal(StatusCodes.Status202Accepted, status);
    }

    /// <summary>The status code for a request from <paramref name="client" />; one let through gets a 202.</summary>
    private static async Task<int> InvokeAsync(string allowedClient, IPAddress? client)
    {
        var middleware = new ClientAllowListMiddleware(
            context =>
            {
                context.Response.StatusCode = StatusCodes.Status202Accepted;
                return Task.CompletedTask;
            },
            Options.Create(new BridgeOptions { AllowedClients = [allowedClient] }),
            NullLogger<ClientAllowListMiddleware>.Instance);
        var context = new DefaultHttpContext { Connection = { RemoteIpAddress = client } };

        await middleware.InvokeAsync(context);

        return context.Response.StatusCode;
    }
}
