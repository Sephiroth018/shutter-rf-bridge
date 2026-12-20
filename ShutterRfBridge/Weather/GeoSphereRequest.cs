using System.Text.Json;

namespace ShutterRfBridge.Weather;

/// <summary>A request to GeoSphere Austria's dataset API.</summary>
internal static class GeoSphereRequest
{
    /// <summary>
    ///     Options for GeoSphere's JSON whose keys are lower case apart from a few, such as the stations' <c>RR</c>:
    ///     matched case-insensitively, with every annotated member required.
    /// </summary>
    public static readonly JsonSerializerOptions CaseInsensitiveJsonOptions = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    /// <summary>Gets <paramref name="url" /> and reads its JSON as <typeparamref name="TResponse" />.</summary>
    /// <exception cref="HttpRequestException">
    ///     The request failed or didn't succeed, with GeoSphere's reason where it gives one.
    /// </exception>
    /// <exception cref="IOException">The response broke off while its body was read.</exception>
    /// <exception cref="OperationCanceledException">
    ///     The request was cancelled: a <see cref="TaskCanceledException" /> while it is sent, the base type while
    ///     the body is read.
    /// </exception>
    /// <exception cref="JsonException">The response isn't a <typeparamref name="TResponse" />.</exception>
    public static async Task<TResponse> GetFromJsonAsync<TResponse>(
        HttpClient httpClient,
        string url,
        JsonSerializerOptions jsonOptions,
        CancellationToken cancellationToken)
    {
        // Headers only, so the JSON is read from the stream and a failure while reading it surfaces as documented.
        using var response =
            await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Response status code {(int)response.StatusCode} ({response.ReasonPhrase}){ReadErrorDetail(body)}",
                null, response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<TResponse>(jsonOptions, cancellationToken)
               ?? throw new JsonException($"The {typeof(TResponse).Name} is null.");
    }

    /// <summary>
    ///     Why <see cref="GetFromJsonAsync{TResponse}" /> failed with <paramref name="exception" />, or
    ///     <see langword="null" /> when it isn't one of the failures it documents.
    /// </summary>
    public static string? DescribeFailure(Exception exception) => exception switch
    {
        // An IOException (HttpIOException) comes from a response that breaks off while its body is read.
        HttpRequestException or IOException => $"request failed: {exception.Message}",
        OperationCanceledException => "timed out",
        JsonException => $"unreadable response: {exception.Message}",
        _ => null
    };

    // GeoSphere explains a rejected request in the JSON's "detail", e.g. which station IDs it doesn't know.
    private static string ReadErrorDetail(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<ErrorResponse>(body, CaseInsensitiveJsonOptions) is { } error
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
