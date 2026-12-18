using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using ShutterRfBridge.Tests.Common;

namespace ShutterRfBridge.EndToEndTests.TestSupport;

/// <summary>
///     The service with its own NLog, whose console target writes to a file that <see cref="ReadLog" /> reads. Every
///     request meant for GeoSphere goes to the given <see cref="GeoSphereServer" />.
/// </summary>
internal sealed class EndToEndTestApplication : BridgeApplication
{
    private readonly string _logFile = Path.GetTempFileName();
    private readonly GeoSphereRedirectHandler _redirectHandler;

    public EndToEndTestApplication(GeoSphereServer server)
    {
        _redirectHandler = new GeoSphereRedirectHandler(server);
        // The console target as a file, which the test can read while the service runs.
        SetSetting("NLog:targets:console:type", "File");
        SetSetting("NLog:targets:console:fileName", _logFile);
        SetSetting("NLog:targets:console:keepFileOpen", "false");
    }

    /// <summary>The lines the service has logged so far.</summary>
    public IEnumerable<string> ReadLog() => File.ReadLines(_logFile);

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _redirectHandler.Dispose();
        File.Delete(_logFile);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        // GeoSphere's are the service's only HTTP clients.
        builder.ConfigureServices(services => services.ConfigureHttpClientDefaults(client =>
            client.ConfigurePrimaryHttpMessageHandler(() => _redirectHandler)));
    }
}
