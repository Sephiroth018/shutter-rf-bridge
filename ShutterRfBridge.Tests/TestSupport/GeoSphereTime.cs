using System.Globalization;

namespace ShutterRfBridge.Tests.TestSupport;

internal static class GeoSphereTime
{
    /// <summary><paramref name="time" /> as GeoSphere writes it: without seconds, e.g. 2026-11-23T18:15+00:00.</summary>
    public static string Format(DateTimeOffset time) =>
        time.ToString("yyyy-MM-ddTHH:mmzzz", CultureInfo.InvariantCulture);
}
