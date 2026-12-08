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
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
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
        using var response = await httpClient.GetAsync(url, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Response status code {(int)response.StatusCode} ({response.ReasonPhrase}){ReadErrorDetail(body)}.",
                null, response.StatusCode);
        }

        var measurements =
            await response.Content.ReadFromJsonAsync<StationMeasurementResponse>(JsonOptions, cancellationToken)
            ?? throw new JsonException("The station response is null.");
        return measurements.ToMeasurements();
    }

    // GeoSphere explains a rejected request in the JSON's "detail", e.g. which station IDs it doesn't know.
    private static string ReadErrorDetail(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<ErrorResponse>(body, JsonOptions) is { } error
                ? $": {error.Detail}"
                : string.Empty;
        }
        catch (JsonException)
        {
            // Not GeoSphere's error format, e.g. a proxy's HTML page: the status alone says what happened.
            return string.Empty;
        }
    }

    private sealed record ErrorResponse(string Detail);
}
