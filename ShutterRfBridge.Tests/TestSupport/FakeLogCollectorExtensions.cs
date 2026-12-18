using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace ShutterRfBridge.Tests.TestSupport;

internal static class FakeLogCollectorExtensions
{
    /// <summary>The level and message of each record collected so far, in the order they were logged.</summary>
    public static IReadOnlyList<(LogLevel Level, string Message)>
        GetLevelsAndMessages(this FakeLogCollector collector) =>
        [.. collector.GetSnapshot().Select(record => (record.Level, record.Message))];
}
