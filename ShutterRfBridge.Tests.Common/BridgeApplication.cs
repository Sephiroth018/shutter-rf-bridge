using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using ShutterRfBridge.Transmission;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Common;

/// <summary>
///     The service in-process, in the Development environment with its dry-run transmitter, made-up remote ID and
///     localhost allow-list. The <see cref="TransmitWorker" /> is left out, so the received commands stay in the
///     <see cref="TransmitQueue" /> for the test to take. The nowcast's requests go to <see cref="NowcastHandler" />,
///     or to the handler given to <see cref="ReplaceGeoSphereHandlers" />, never to GeoSphere.
///     Logging is fake unless <see cref="KeepNLog" /> is called.
/// </summary>
internal sealed class BridgeApplication : WebApplicationFactory<Program>
{
    private readonly List<ServiceDescriptor> _replacedServices = [];
    private readonly Dictionary<string, string?> _settings = [];
    private HttpMessageHandler? _geoSphereHandler;
    private bool _keepsNLog;

    public TransmitQueue Queue => Services.GetRequiredService<TransmitQueue>();

    public SubstitutableHttpMessageHandler NowcastHandler { get; } =
        Substitute.For<SubstitutableHttpMessageHandler>();

    /// <summary>Overrides a configuration value; call before the first request.</summary>
    public void SetSetting(string key, string? value)
    {
        _settings[key] = value;
    }

    /// <summary>Registers <paramref name="instance" /> in place of the service's own; call before the first request.</summary>
    public void ReplaceService<TService>(TService instance) where TService : class
    {
        _replacedServices.Add(ServiceDescriptor.Singleton(instance));
    }

    /// <summary>
    ///     Sends the requests of every GeoSphere client to <paramref name="handler" />, also those that would go to
    ///     <see cref="NowcastHandler" />; call before the first request.
    /// </summary>
    public void ReplaceGeoSphereHandlers(HttpMessageHandler handler)
    {
        _geoSphereHandler = handler;
    }

    /// <summary>Keeps the service's NLog instead of replacing it with fake logging; call before the first request.</summary>
    public void KeepNLog()
    {
        _keepsNLog = true;
    }

    /// <summary>Sends a <c>POST</c> without a body from <paramref name="client" /> and returns the status code.</summary>
    public async Task<int> PostAsync(string path, IPAddress client) =>
        (await SendAsync(HttpMethods.Post, path, client)).StatusCode;

    /// <inheritdoc cref="PostAsync(string, IPAddress)" />
    public Task<int> PostAsync(string path) => PostAsync(path, IPAddress.Loopback);

    /// <summary>Sends a <c>GET</c> from localhost and returns the response.</summary>
    public Task<HttpResponse> GetAsync(string path) => SendAsync(HttpMethods.Get, path, IPAddress.Loopback);

    private async Task<HttpResponse> SendAsync(string method, string path, IPAddress client)
    {
        var context = await Server.SendAsync(request =>
        {
            request.Request.Method = method;
            request.Request.Path = path;
            request.Connection.RemoteIpAddress = client;
        }, TestContext.Current.CancellationToken);
        return context.Response;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(_settings));
        if (!_keepsNLog)
        {
            builder.ConfigureLogging(logging => logging.ClearProviders().AddFakeLogging());
        }

        builder.ConfigureServices(services =>
        {
            services.Remove(services.Single(service => service.ImplementationType == typeof(TransmitWorker)));
            if (_geoSphereHandler is { } handler)
            {
                // GeoSphere's are the service's only HTTP clients.
                services.ConfigureHttpClientDefaults(client =>
                    client.ConfigurePrimaryHttpMessageHandler(() => handler));
            }
            else
            {
                services.AddHttpClient(NowcastClient.HttpClientName)
                    .ConfigurePrimaryHttpMessageHandler(() => NowcastHandler);
            }

            foreach (var service in _replacedServices)
            {
                services.Add(service);
            }
        });
    }
}
