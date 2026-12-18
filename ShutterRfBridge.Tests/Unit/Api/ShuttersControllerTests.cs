using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ShutterRfBridge.Api;
using ShutterRfBridge.Transmission;

namespace ShutterRfBridge.Tests.Unit.Api;

public sealed class ShuttersControllerTests : IDisposable
{
    private readonly TransmitQueue _queue = new(new FakeTimeProvider(), NullLogger<TransmitQueue>.Instance);

    public void Dispose()
    {
        _queue.Dispose();
    }

    [Theory]
    [InlineData(-30536, 35000)]
    [InlineData(-32768, 32768)]
    [InlineData(-1, 65535)]
    [InlineData(32767, 32767)]
    public async Task Up_SignedRunTime_QueuesItReadAsUnsigned(short runtimeMs, int expectedMs)
    {
        new ShuttersController(_queue).Up(3, 500, runtimeMs);

        var command = await _queue.DequeueAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs), Assert.IsType<ShutterMove>(command).RunTime);
    }
}
