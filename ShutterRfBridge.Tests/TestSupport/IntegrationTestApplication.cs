using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute;
using ShutterRfBridge.Tests.Common;
using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.TestSupport;

/// <summary>
///     The service with fake logging instead of NLog. The nowcast's requests go to <see cref="NowcastHandler" /> and the
///     stations' to <see cref="StationHandler" />; any other HTTP client's fail the test, so none reaches GeoSphere.
/// </summary>
internal sealed class IntegrationTestApplication : BridgeApplication
{
    public SubstitutableHttpMessageHandler NowcastHandler { get; } =
        Substitute.For<SubstitutableHttpMessageHandler>();

    public SubstitutableHttpMessageHandler StationHandler { get; } =
        Substitute.For<SubstitutableHttpMessageHandler>();

    /// <summary>What <typeparamref name="TCategory" /> has logged so far.</summary>
    public IReadOnlyList<FakeLogRecord> GetLogRecords<TCategory>() =>
    [
        .. Services.GetFakeLogCollector().GetSnapshot()
            .Where(record => record.Category == typeof(TCategory).FullName)
    ];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureLogging(logging => logging.ClearProviders().AddFakeLogging());
        builder.ConfigureServices(services =>
        {
            services.ConfigureHttpClientDefaults(client =>
                client.ConfigurePrimaryHttpMessageHandler(() => new UnexpectedRequestHandler()));
            services.AddHttpClient(NowcastClient.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => NowcastHandler);
            services.AddHttpClient(StationMeasurementClient.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => StationHandler);
        });
    }
}
