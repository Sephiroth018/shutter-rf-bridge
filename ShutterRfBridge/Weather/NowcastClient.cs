using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace ShutterRfBridge.Weather;

/// <summary>Fetches GeoSphere Austria's rain nowcast (dataset <c>nowcast-v1-15min-1km</c>) for one point.</summary>
public class NowcastClient
{
    /// <summary>The name of the <see cref="HttpClient" /> the client takes from the <see cref="IHttpClientFactory" />.</summary>
    public const string HttpClientName = nameof(NowcastClient);

    private const string DatasetAddress =
        "https://dataset.api.hub.geosphere.at/v1/timeseries/forecast/nowcast-v1-15min-1km";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    private readonly IHttpClientFactory _httpClientFactory;

    public NowcastClient(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>
    ///     Gets the latest run with all its steps: without a start and an end, GeoSphere answers the whole run, up to
    ///     3 hours from its reference time.
    /// </summary>
    /// <exception cref="HttpRequestException">
    ///     The request failed or didn't succeed, with GeoSphere's reason where it gives one.
    /// </exception>
    /// <exception cref="IOException">The response broke off while its body was read.</exception>
    /// <exception cref="OperationCanceledException">
    ///     The request was cancelled: a <see cref="TaskCanceledException" /> while it is sent, the base type while
    ///     the body is read.
    /// </exception>
    /// <exception cref="JsonException">The response isn't a nowcast for one point.</exception>
    public async Task<Nowcast> GetLatestRunAsync(Coordinates coordinates, CancellationToken cancellationToken)
    {
        var url = QueryHelpers.AddQueryString(DatasetAddress, new Dictionary<string, string?>
        {
            ["parameters"] = "rr",
            ["lat_lon"] =
                string.Create(CultureInfo.InvariantCulture, $"{coordinates.Latitude},{coordinates.Longitude}")
        });
        var httpClient = _httpClientFactory.CreateClient(HttpClientName);
        var response =
            await GeoSphereRequest.GetFromJsonAsync<NowcastResponse>(httpClient, url, JsonOptions, cancellationToken);
        return response.ToNowcast();
    }

    /// <summary>
    ///     Why <see cref="GetLatestRunAsync" /> failed with <paramref name="exception" />, or <see langword="null" />
    ///     when it isn't one of the failures it documents.
    /// </summary>
    public static string? DescribeFailure(Exception exception) => exception switch
    {
        // An IOException (HttpIOException) comes from a response that breaks off while its body is read.
        HttpRequestException or IOException => $"request failed: {exception.Message}",
        OperationCanceledException => "timed out",
        JsonException => $"unreadable response: {exception.Message}",
        _ => null
    };
}
