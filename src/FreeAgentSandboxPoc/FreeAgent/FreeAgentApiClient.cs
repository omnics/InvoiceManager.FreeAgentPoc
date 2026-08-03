using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.FreeAgent;

public sealed class FreeAgentApiClient(HttpClient httpClient, TokenProvider tokenProvider, FreeAgentOptions options)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public Task<ApiResponse<T>> GetAsync<T>(string command, string resource, CancellationToken cancellationToken = default) =>
        SendAsync<T>(command, HttpMethod.Get, resource, null, cancellationToken);

    public Task<ApiResponse<T>> PostAsync<T>(string command, string resource, object body, CancellationToken cancellationToken = default) =>
        SendAsync<T>(command, HttpMethod.Post, resource, body, cancellationToken);

    public Task<ApiResponse<T>> PutAsync<T>(string command, string resource, object body, CancellationToken cancellationToken = default) =>
        SendAsync<T>(command, HttpMethod.Put, resource, body, cancellationToken);

    public Task<ApiResponse<JsonElement>> DeleteAsync(string command, string resource, CancellationToken cancellationToken = default) =>
        SendAsync<JsonElement>(command, HttpMethod.Delete, resource, null, cancellationToken, allowEmptyBody: true);

    public async Task<ApiResponse<T>> SendAsync<T>(
        string command,
        HttpMethod method,
        string resource,
        object? body,
        CancellationToken cancellationToken = default,
        bool allowEmptyBody = false)
    {
        var uri = ResolveSandboxUri(resource);
        var (token, tokenError) = await tokenProvider.GetAccessTokenAsync(command, cancellationToken);
        if (tokenError is not null)
        {
            return ApiResponse<T>.Failure(tokenError, uri);
        }

        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("InvoiceManager-FreeAgentSandboxPoc/1.0");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return ApiResponse<T>.Failure(
                    CommandResult.FromHttp(command, method, uri, response.StatusCode, response.ReasonPhrase,
                        TokenProvider.SafeHeaders(response), ParseError(responseBody)), uri, (int)response.StatusCode);
            }

            if (allowEmptyBody && string.IsNullOrWhiteSpace(responseBody))
            {
                return ApiResponse<T>.Success(default!, uri, (int)response.StatusCode, response.Headers.Location);
            }

            var value = JsonSerializer.Deserialize<T>(responseBody, JsonOptions);
            return value is null
                ? ApiResponse<T>.Failure(CommandResult.Failure(command, Outcome.DeserialisationFailed,
                    "FreeAgent returned an empty JSON value."), uri, (int)response.StatusCode)
                : ApiResponse<T>.Success(value, uri, (int)response.StatusCode, response.Headers.Location);
        }
        catch (HttpRequestException exception)
        {
            return ApiResponse<T>.Failure(CommandResult.Failure(command, Outcome.TransportFailed,
                "The FreeAgent sandbox could not be reached.", new { exception.Message }), uri);
        }
        catch (JsonException exception)
        {
            return ApiResponse<T>.Failure(CommandResult.Failure(command, Outcome.DeserialisationFailed,
                "The FreeAgent response could not be deserialised.", new { exception.Message }), uri);
        }
    }

    public Uri ResolveSandboxUri(string resource)
    {
        var uri = Uri.TryCreate(resource, UriKind.Absolute, out var absolute)
            ? absolute
            : new Uri(options.ApiBase, resource.TrimStart('/'));
        if (!uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !uri.Host.Equals(options.ApiBase.Host, StringComparison.OrdinalIgnoreCase) ||
            !uri.AbsolutePath.StartsWith("/v2/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Refusing non-sandbox FreeAgent URI: {uri.GetLeftPart(UriPartial.Path)}");
        }
        return uri;
    }

    private static object? ParseError(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(Redactor.RedactJson(body));
        }
        catch (JsonException)
        {
            return Redactor.BoundedBody(body);
        }
    }
}
