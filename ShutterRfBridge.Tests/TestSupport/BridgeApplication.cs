using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ShutterRfBridge.Transmission;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.TestSupport;

/// <summary>
///     The service in-process, in the Development environment with its dry-run transmitter, made-up remote ID and
///     localhost allow-list. The <see cref="TransmitWorker" /> is left out, so the received commands stay in the
///     <see cref="TransmitQueue" /> for the test to take. The nowcast's requests go to <see cref="NowcastHandler" />,
///     or with <see cref="RedirectGeoSphere" /> to a local server, never to GeoSphere.
/// </summary>
internal sealed class BridgeApplication : WebApplicationFactory<Program>
{
    private readonly List<ServiceDescriptor> _replacedServices = [];
    private readonly Dictionary<string, string?> _settings = [];
    private GeoSphereServer? _geoSphereServer;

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
    ///     Sends the requests of every GeoSphere client to <paramref name="server" /> over real HTTP, in place of any
    ///     substituted handler; call before the first request.
    /// </summary>
    public void RedirectGeoSphere(GeoSphereServer server)
    {
        _geoSphereServer = server;
    }

    /// <summary>Sends a <c>POST</c> without a body from <paramref name="client" /> and returns the status code.</summary>
    public async Task<int> PostAsync(string path, IPAddress? client) =>
        (await SendAsync(HttpMethods.Post, path, client)).StatusCode;

    /// <inheritdoc cref="PostAsync(string, IPAddress?)" />
    public Task<int> PostAsync(string path) => PostAsync(path, IPAddress.Loopback);

    /// <summary>Sends a <c>GET</c> from localhost and returns the response.</summary>
    public Task<HttpResponse> GetAsync(string path) => SendAsync(HttpMethods.Get, path, IPAddress.Loopback);

    private async Task<HttpResponse> SendAsync(string method, string path, IPAddress? client)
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
        builder.ConfigureServices(services =>
        {
            services.Remove(services.Single(service => service.ImplementationType == typeof(TransmitWorker)));
            services.AddHttpClient(NowcastClient.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => NowcastHandler);
            if (_geoSphereServer is { } server)
            {
                // After the substituted handlers, since the last primary handler wins.
                string[] clientNames = [NowcastClient.HttpClientName, StationMeasurementClient.HttpClientName];
                foreach (var clientName in clientNames)
                {
                    services.AddHttpClient(clientName)
                        .ConfigurePrimaryHttpMessageHandler(() => new GeoSphereRedirectHandler(server));
                }
            }

            foreach (var service in _replacedServices)
            {
                services.Add(service);
            }
        });
    }
}
