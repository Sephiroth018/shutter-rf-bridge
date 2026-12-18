using ShutterRfBridge.Weather;

namespace ShutterRfBridge.Tests.Unit.Weather;

public sealed class GeoSphereRequestTests
{
    [Fact]
    public void DescribeFailure_CancelledWhileReadingTheBody_ReturnsTimedOut()
    {
        // JsonSerializer throws the base type when the token fires while it reads.
        var reason = GeoSphereRequest.DescribeFailure(new OperationCanceledException());

        Assert.Equal("timed out", reason);
    }

    [Fact]
    public void DescribeFailure_OtherException_ReturnsNull()
    {
        var reason = GeoSphereRequest.DescribeFailure(new InvalidOperationException());

        Assert.Null(reason);
    }
}
