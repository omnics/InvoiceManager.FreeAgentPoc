using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.FreeAgent;

public sealed class TokenProvider(HttpClient httpClient, UserSecretsStore secretsStore, FreeAgentOptions options)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _accessToken;

    public async Task<(string? Token, CommandResult? Error)> GetAccessTokenAsync(
        string command,
        CancellationToken cancellationToken = default)
    {
        if (_accessToken is not null)
        {
            return (_accessToken, null);
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_accessToken is not null)
            {
                return (_accessToken, null);
            }

            var values = await secretsStore.ReadAsync(cancellationToken);
            var current = FreeAgentOptions.From(values);
            if (!current.HasClientCredentials || string.IsNullOrWhiteSpace(current.RefreshToken))
            {
                return (null, CommandResult.Failure(command, Outcome.AuthenticationFailed,
                    "OAuth credentials or refresh token are missing from the POC user-secrets store."));
            }

            var response = await RequestTokenAsync(current, new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = current.RefreshToken
            }, cancellationToken);
            if (response.Token is null)
            {
                return (null, response.Error);
            }

            // FreeAgent rotates refresh tokens. Persist the replacement before exposing the access token.
            await secretsStore.SetAsync("FreeAgent:RefreshToken", response.Token.RefreshToken, cancellationToken);
            _accessToken = response.Token.AccessToken;
            return (_accessToken, null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(TokenResponse? Token, CommandResult? Error)> ExchangeCodeAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        if (!options.HasClientCredentials)
        {
            return (null, CommandResult.Failure("auth login", Outcome.AuthenticationFailed,
                "Client credentials are missing from the POC user-secrets store."));
        }

        return await RequestTokenAsync(options, new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = options.RedirectUri.AbsoluteUri
        }, cancellationToken);
    }

    private async Task<(TokenResponse? Token, CommandResult? Error)> RequestTokenAsync(
        FreeAgentOptions current,
        Dictionary<string, string> fields,
        CancellationToken cancellationToken)
    {
        fields["client_id"] = current.ClientId!;
        fields["client_secret"] = current.ClientSecret!;
        using var request = new HttpRequestMessage(HttpMethod.Post, current.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(fields)
        };
        request.Headers.UserAgent.ParseAdd("InvoiceManager-FreeAgentSandboxPoc/1.0");

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return (null, CommandResult.FromHttp("oauth token", HttpMethod.Post, current.TokenEndpoint,
                    response.StatusCode, response.ReasonPhrase, SafeHeaders(response), Redactor.BoundedBody(body)));
            }

            var token = JsonSerializer.Deserialize<TokenResponse>(body, JsonOptions);
            return token is null || string.IsNullOrWhiteSpace(token.AccessToken) || string.IsNullOrWhiteSpace(token.RefreshToken)
                ? (null, CommandResult.Failure("oauth token", Outcome.DeserialisationFailed,
                    "The token response did not contain both access and refresh tokens."))
                : (token, null);
        }
        catch (HttpRequestException exception)
        {
            return (null, CommandResult.Failure("oauth token", Outcome.TransportFailed,
                "The OAuth token endpoint could not be reached.", new { exception.Message }));
        }
        catch (JsonException exception)
        {
            return (null, CommandResult.Failure("oauth token", Outcome.DeserialisationFailed,
                "The OAuth token response was not valid JSON.", new { exception.Message }));
        }
    }

    internal static Dictionary<string, string> SafeHeaders(HttpResponseMessage response)
    {
        var allowed = new[] { "Retry-After", "X-RateLimit-Limit", "X-RateLimit-Remaining", "X-RateLimit-Reset", "Location" };
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in allowed)
        {
            if (response.Headers.TryGetValues(name, out var values))
            {
                result[name] = string.Join(", ", values);
            }
        }
        return result;
    }
}
