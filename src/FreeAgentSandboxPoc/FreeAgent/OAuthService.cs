using System.Net;
using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.FreeAgent;

public sealed class OAuthService(
    FreeAgentOptions options,
    TokenProvider tokenProvider,
    UserSecretsStore secretsStore,
    FreeAgentApiClient apiClient)
{
    public async Task<CommandResult> LoginAsync(CancellationToken cancellationToken = default)
    {
        const string command = "auth login";
        if (!options.HasClientCredentials)
        {
            return CommandResult.Failure(command, Outcome.AuthenticationFailed,
                "Client credentials are missing. Add them to this project's user-secrets store first.");
        }

        var state = OAuthSupport.CreateState();
        var authorizationUri = OAuthSupport.BuildAuthorizationUri(options, state);
        using var listener = new HttpListener();
        listener.Prefixes.Add(options.RedirectUri.AbsoluteUri);
        try
        {
            listener.Start();
        }
        catch (HttpListenerException exception)
        {
            return CommandResult.Failure(command, Outcome.TransportFailed,
                $"The loopback callback listener could not start on {options.RedirectUri}.", new { exception.Message });
        }

        Console.WriteLine($"Opening sandbox authorisation at host: {authorizationUri.Host}");
        OAuthSupport.OpenBrowser(authorizationUri);

        HttpListenerContext context;
        try
        {
            context = await listener.GetContextAsync().WaitAsync(TimeSpan.FromMinutes(3), cancellationToken);
        }
        catch (TimeoutException)
        {
            return CommandResult.Failure(command, Outcome.AuthenticationFailed,
                "OAuth authorisation timed out after three minutes.");
        }

        var callback = context.Request.Url!;
        var receivedState = OAuthSupport.QueryValue(callback, "state");
        var code = OAuthSupport.QueryValue(callback, "code");
        var oauthError = OAuthSupport.QueryValue(callback, "error");
        if (!OAuthSupport.FixedTimeStateEquals(state, receivedState))
        {
            await OAuthSupport.WriteBrowserResponseAsync(context.Response, "Authorization rejected: invalid state.");
            return CommandResult.Failure(command, Outcome.AuthenticationFailed,
                "OAuth state validation failed; no token request was made.");
        }
        if (!string.IsNullOrWhiteSpace(oauthError) || string.IsNullOrWhiteSpace(code))
        {
            await OAuthSupport.WriteBrowserResponseAsync(context.Response, "Authorization was denied or failed.");
            return CommandResult.Failure(command, Outcome.AuthenticationFailed,
                "FreeAgent did not return an authorization code.", new { error = oauthError });
        }

        var exchange = await tokenProvider.ExchangeCodeAsync(code, cancellationToken);
        if (exchange.Token is null)
        {
            await OAuthSupport.WriteBrowserResponseAsync(context.Response, "Token exchange failed; return to the terminal.");
            return exchange.Error!;
        }

        await secretsStore.SetAsync("FreeAgent:RefreshToken", exchange.Token.RefreshToken, cancellationToken);
        await OAuthSupport.WriteBrowserResponseAsync(context.Response, "FreeAgent sandbox authorized. You may close this tab.");
        return await StatusAsync(cancellationToken);
    }

    public async Task<CommandResult> StatusAsync(CancellationToken cancellationToken = default)
    {
        const string command = "auth status";
        var company = await apiClient.GetAsync<CompanyEnvelope>(command, "company", cancellationToken);
        if (!company.IsSuccess)
        {
            return company.Error!;
        }
        var users = await apiClient.GetAsync<UsersEnvelope>(command, "users?view=active_staff", cancellationToken);
        if (!users.IsSuccess)
        {
            return users.Error!;
        }
        var highestAccess = users.Value!.Users.OrderByDescending(user => user.PermissionLevel).FirstOrDefault();
        return CommandResult.Success(command, "Sandbox OAuth is valid.", new
        {
            host = options.ApiBase.Host,
            company = company.Value!.Company.Name,
            company.Value.Company.Subdomain,
            user = highestAccess is null ? null : new
            {
                name = string.Join(' ', highestAccess.FirstName, highestAccess.LastName).Trim(),
                highestAccess.Role,
                highestAccess.PermissionLevel
            }
        });
    }

    public async Task<CommandResult> ForgetAsync(CancellationToken cancellationToken = default)
    {
        await secretsStore.RemoveAsync("FreeAgent:RefreshToken", cancellationToken);
        return CommandResult.Success("auth forget", "The locally stored refresh token was removed.");
    }
}
