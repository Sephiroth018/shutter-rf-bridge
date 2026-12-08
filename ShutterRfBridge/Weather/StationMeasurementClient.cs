using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace ShutterRfBridge.Weather;

/// <summary>Fetches the rain measured by GeoSphere Austria's weather stations (dataset <c>tawes-v1-10min</c>).</summary>
public class StationMeasurementClient
{
    /// <summary>The name of the <see cref="HttpClient" /> the client takes from the <see cref="IHttpClientFactory" />.</summary>
    public const string HttpClientName = nameof(StationMeasurementClient);

    private const string DatasetAddress = "https://dataset.api.hub.geosphere.at/v1/station/current/tawes-v1-10min";

    // The keys are lower case apart from the parameters' RR and RRM.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    private readonly IHttpClientFactory _httpClientFactory;

    public StationMeasurementClient(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>
    ///     Gets the latest measurement of each of <paramref name="stationIds" /> that has one; a station without a value,
    ///     or one the response leaves out, has none.
    /// </summary>
    /// <exception cref="HttpRequestException">
    ///     The request failed or didn't succeed, with GeoSphere's reason where it gives one: an unknown station ID fails
    ///     the whole request.
    /// </exception>
    /// <exception cref="IOException">The response broke off while its body was read.</exception>
    /// <exception cref="OperationCanceledException">
    ///     The request was cancelled: a <see cref="TaskCanceledException" /> while it is sent, the base type while
    ///     the body is read.
    /// </exception>
    /// <exception cref="JsonException">The response isn't a station response.</exception>
    public async Task<IReadOnlyList<RainMeasurement>> GetLatestAsync(
        IReadOnlyList<string> stationIds,
        CancellationToken cancellationToken)
    {
        var url = QueryHelpers.AddQueryString(DatasetAddress, new Dictionary<string, string?>
        {
            ["parameters"] = "RR,RRM",
            ["station_ids"] = string.Join(',', stationIds)
        });
        var httpClient = _httpClientFactory.CreateClient(HttpClientName);
        var response = await GeoSphereRequest.GetFromJsonAsync<StationMeasurementResponse>(httpClient, url,
            JsonOptions, cancellationToken);
        return response.ToMeasurements();
    }
}
