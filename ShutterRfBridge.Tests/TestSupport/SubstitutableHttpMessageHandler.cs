using System.Net;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ShutterRfBridge.Tests.TestSupport;

/// <summary>
///     An <see cref="HttpMessageHandler" /> for <c>Substitute.For</c>: its protected <c>SendAsync</c> forwards to the
///     public <see cref="SendRequestAsync" />, which a substitute can configure.
/// </summary>
public abstract class SubstitutableHttpMessageHandler : HttpMessageHandler
{
    public abstract Task<HttpResponseMessage> SendRequestAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken);

    /// <summary>
    ///     Makes the substitute answer every request with <paramref name="status" /> and <paramref name="body" />,
    ///     handing each request to <paramref name="onRequest" /> first.
    /// </summary>
    public void Respond(HttpStatusCode status, string body, Action<HttpRequestMessage>? onRequest = null)
    {
        SendRequestAsync(Arg.Do<HttpRequestMessage>(request => onRequest?.Invoke(request)),
                Arg.Any<CancellationToken>())
            .Returns(_ => CreateResponse(status, body));
    }

    /// <summary>A response with <paramref name="status" /> and <paramref name="body" />, e.g. to complete a held request.</summary>
    public static HttpResponseMessage CreateResponse(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body) };

    /// <summary>Checks that the substitute received exactly <paramref name="count" /> requests.</summary>
    public Task ReceivedRequests(int count) =>
        this.Received(count).SendRequestAsync(Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>());

    /// <summary>
    ///     Makes the substitute hold every request until the test completes the returned source, or the request is
    ///     cancelled.
    /// </summary>
    public TaskCompletionSource<HttpResponseMessage> Hold()
    {
        var response =
            new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        SendRequestAsync(Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var cancellationToken = call.Arg<CancellationToken>();
            cancellationToken.Register(() => response.TrySetCanceled(cancellationToken));
            return response.Task;
        });
        return response;
    }

    /// <summary>Makes the substitute fail every request with <paramref name="exception" />.</summary>
    public void Fail(Exception exception)
    {
        SendRequestAsync(Arg.Any<HttpRequestMessage>(), Arg.Any<CancellationToken>()).ThrowsAsync(exception);
    }

    protected sealed override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken) =>
        SendRequestAsync(request, cancellationToken);
}
