namespace FreeAgentSandboxPoc.FreeAgent;

public sealed record FreeAgentOptions(
    Uri ApiBase,
    Uri AuthorizationEndpoint,
    Uri TokenEndpoint,
    Uri RedirectUri,
    string? ClientId,
    string? ClientSecret,
    string? RefreshToken)
{
    public static readonly Uri SandboxApiBase = new("https://api.sandbox.freeagent.com/v2/");
    public static readonly Uri SandboxAuthorizationEndpoint = new("https://api.sandbox.freeagent.com/v2/approve_app");
    public static readonly Uri SandboxTokenEndpoint = new("https://api.sandbox.freeagent.com/v2/token_endpoint");
    public static readonly Uri LoopbackRedirect = new("http://127.0.0.1:53682/callback/");

    public static FreeAgentOptions From(IReadOnlyDictionary<string, string?> values) => new(
        SandboxApiBase,
        SandboxAuthorizationEndpoint,
        SandboxTokenEndpoint,
        LoopbackRedirect,
        Get(values, "FreeAgent:ClientId"),
        Get(values, "FreeAgent:ClientSecret"),
        Get(values, "FreeAgent:RefreshToken"));

    public bool HasClientCredentials =>
        !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

    private static string? Get(IReadOnlyDictionary<string, string?> values, string key) =>
        values.TryGetValue(key, out var value) ? value : null;
}
