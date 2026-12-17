using NLog;
using NLog.Extensions.Logging;
using NLog.Web;
using ShutterRfBridge;
using ShutterRfBridge.Api;
using ShutterRfBridge.Configuration;
using ShutterRfBridge.Logging;

// The config files sit next to the program, whatever folder it is started from.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args, ContentRootPath = AppContext.BaseDirectory
});
// Added before anything reads the configuration, NLog included.
builder.Configuration.AddSettingsFile(Environment.GetEnvironmentVariable(SettingsFileConfiguration.DirectoryVariable));

builder.Logging.ClearProviders();
// Its own LogFactory, since all instances of the service in a process, as in the tests, would share the LogManager's.
// The renderer is registered before the NLog section is loaded, whose journal target's layout uses it.
builder.UseNLog(new NLogAspNetCoreOptions { ShutdownOnDispose = true }, services => new LogFactory().Setup()
    .SetupExtensions(extensions => extensions.RegisterLayoutRenderer<JournalPriorityLayoutRenderer>())
    .LoadConfigurationFromSection(services.GetRequiredService<IConfiguration>())
    .LogFactory);

// Tells systemd once the host has started and handles its stop signal; does nothing outside systemd.
builder.Services.AddSystemd();

builder.Services.AddBridgeServices(builder.Environment);

var app = builder.Build();
// After the allow-list, which logs its own refusals.
app.UseMiddleware<ClientAllowListMiddleware>();
app.UseMiddleware<RejectedRequestLoggingMiddleware>();
app.MapControllers();

// A failed background service stops the host, which still ends with exit code 0; systemd restarts on a non-zero one.
// Resolved before running, since the host disposes its services when it stops.
var backgroundServices = app.Services.GetServices<IHostedService>().OfType<BackgroundService>().ToList();
await app.RunAsync();
return backgroundServices.Any(service => service.ExecuteTask is { IsFaulted: true }) ? 1 : 0;
