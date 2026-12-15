using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace ShutterRfBridge.EndToEndTests.TestSupport;

/// <summary>
///     A local server that plays GeoSphere over real HTTP: it answers each dataset path it was given and any other with
///     404. The requests reach it through a <see cref="GeoSphereRedirectHandler" />.
/// </summary>
internal sealed class GeoSphereServer : IAsyncDisposable
{
    private readonly Dictionary<string, RequestDelegate> _answers = [];
    private readonly WebApplication _application;
    private readonly Dictionary<string, TaskCompletionSource> _awaitedHeaders = [];

    public GeoSphereServer()
    {
        // Empty, so that neither the service's appsettings.json next to the tests nor an ASPNETCORE_ variable applies.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        _application = builder.Build();
        _application.Run(AnswerAsync);
    }

    /// <summary>The address with the port the system chose; known once the server has started.</summary>
    public Uri Address => new(_application.Urls.Single());

    public async ValueTask DisposeAsync()
    {
        await _application.DisposeAsync();
    }

    public Task StartAsync() => _application.StartAsync(TestContext.Current.CancellationToken);

    /// <summary>Answers requests to <paramref name="path" /> with <paramref name="status" /> and <paramref name="body" />.</summary>
    public void Respond(string path, HttpStatusCode status, byte[] body)
    {
        _answers[path] = async context =>
        {
            StartJson(context.Response, status, body.Length);
            await context.Response.Body.WriteAsync(body, context.RequestAborted);
        };
    }

    /// <summary>
    ///     Answers a request to <paramref name="path" /> with the first half of <paramref name="body" />, then drops
    ///     the connection. Good for one request: only the first one's abort waits for the client to have the headers.
    /// </summary>
    public void BreakOff(string path, byte[] body)
    {
        var headersReceived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _awaitedHeaders[path] = headersReceived;
        _answers[path] = async context =>
        {
            StartJson(context.Response, HttpStatusCode.OK, body.Length);
            await context.Response.Body.WriteAsync(body.AsMemory(0, body.Length / 2), context.RequestAborted);
            await context.Response.Body.FlushAsync(context.RequestAborted);
            // An abort that overtakes the headers would fail the request before its body is read.
            await headersReceived.Task.WaitAsync(context.RequestAborted);
            context.Abort();
        };
    }

    /// <summary>Tells the server that the client has the headers of the answer from <paramref name="path" />.</summary>
    public void ConfirmHeaders(string path)
    {
        if (_awaitedHeaders.TryGetValue(path, out var headersReceived))
        {
            headersReceived.TrySetResult();
        }
    }

    private static void StartJson(HttpResponse response, HttpStatusCode status, int length)
    {
        response.StatusCode = (int)status;
        response.ContentType = "application/json";
        response.ContentLength = length;
    }

    private Task AnswerAsync(HttpContext context)
    {
        if (_answers.TryGetValue(context.Request.Path, out var answer))
        {
            return answer(context);
        }

        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return Task.CompletedTask;
    }
}
