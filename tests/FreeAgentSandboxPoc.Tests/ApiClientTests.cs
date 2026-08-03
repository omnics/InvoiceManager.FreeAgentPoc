using System.Net;
using System.Text;
using FreeAgentSandboxPoc.FreeAgent;
using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.Tests;

public sealed class ApiClientTests
{
    [Fact]
    public async Task RefreshRotationIsPersistedBeforeAuthenticatedRequestCompletes()
    {
        var temporaryDirectory = Path.Combine(Path.GetTempPath(), $"freeagent-poc-{Guid.NewGuid():N}");
        var secretsPath = Path.Combine(temporaryDirectory, "secrets.json");
        try
        {
            var store = new UserSecretsStore(secretsPath);
            await store.SetAsync("FreeAgent:ClientId", "client");
            await store.SetAsync("FreeAgent:ClientSecret", "secret");
            await store.SetAsync("FreeAgent:RefreshToken", "old-refresh");
            var values = await store.ReadAsync();
            var options = FreeAgentOptions.From(values);
            var apiRequestObservedAfterPersistence = false;
            var handler = new StubHandler(async request =>
            {
                if (request.RequestUri == FreeAgentOptions.SandboxTokenEndpoint)
                {
                    return Json(HttpStatusCode.OK,
                        "{\"access_token\":\"access\",\"refresh_token\":\"rotated\",\"token_type\":\"bearer\"}");
                }

                var current = await store.ReadAsync();
                apiRequestObservedAfterPersistence = current["FreeAgent:RefreshToken"] == "rotated";
                Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                Assert.Equal("access", request.Headers.Authorization?.Parameter);
                return Json(HttpStatusCode.OK,
                    "{\"company\":{\"url\":\"https://api.sandbox.freeagent.com/v2/company\",\"name\":\"Omnics Sandbox\",\"subdomain\":\"omnicssandbox\"}}");
            });
            using var http = new HttpClient(handler);
            var tokens = new TokenProvider(http, store, options);
            var client = new FreeAgentApiClient(http, tokens, options);

            var response = await client.GetAsync<CompanyEnvelope>("test", "company");

            Assert.True(response.IsSuccess);
            Assert.True(apiRequestObservedAfterPersistence);
            Assert.Equal("rotated", (await store.ReadAsync())["FreeAgent:RefreshToken"]);
        }
        finally
        {
            if (Directory.Exists(temporaryDirectory)) Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task PaginationContinuesUntilAPartialPageAndThenFiltersLocally()
    {
        var temporaryDirectory = Path.Combine(Path.GetTempPath(), $"freeagent-poc-{Guid.NewGuid():N}");
        try
        {
            var store = new UserSecretsStore(Path.Combine(temporaryDirectory, "secrets.json"));
            await store.SetAsync("FreeAgent:ClientId", "client");
            await store.SetAsync("FreeAgent:ClientSecret", "secret");
            await store.SetAsync("FreeAgent:RefreshToken", "refresh");
            var pageRequests = 0;
            var handler = new StubHandler(request =>
            {
                if (request.RequestUri == FreeAgentOptions.SandboxTokenEndpoint)
                {
                    return Task.FromResult(Json(HttpStatusCode.OK,
                        "{\"access_token\":\"access\",\"refresh_token\":\"rotated\"}"));
                }
                pageRequests++;
                var page = OAuthSupport.QueryValue(request.RequestUri!, "page");
                var count = page == "1" ? 25 : 1;
                var offset = page == "1" ? 0 : 25;
                var bills = Enumerable.Range(offset, count).Select(index =>
                    $$"""{"url":"https://api.sandbox.freeagent.com/v2/bills/{{index}}","contact":"https://api.sandbox.freeagent.com/v2/contacts/1","reference":"IMFA-POC-{{index}}","dated_on":"2026-08-01","due_on":"2026-08-31","currency":"GBP","total_value":"{{index}}","paid_value":"0","due_value":"{{index}}","status":"Open","bill_items":[]}""");
                return Task.FromResult(Json(HttpStatusCode.OK, $"{{\"bills\":[{string.Join(',', bills)}]}}"));
            });
            using var http = new HttpClient(handler);
            var options = FreeAgentOptions.From(await store.ReadAsync());
            var client = new FreeAgentApiClient(http, new TokenProvider(http, store, options), options);
            var service = new FreeAgentService(client);

            var result = await service.FindBillsAsync(null, null, null, 25m, null, "POC", null);

            Assert.Equal(Outcome.Succeeded, result.Outcome);
            Assert.Equal(2, pageRequests);
            Assert.Contains("1 matching", result.Summary);
        }
        finally
        {
            if (Directory.Exists(temporaryDirectory)) Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    [Fact]
    public void RefusesProductionAndNonApiUris()
    {
        var options = FreeAgentOptions.From(new Dictionary<string, string?>());
        using var http = new HttpClient(new StubHandler(_ => throw new InvalidOperationException()));
        var client = new FreeAgentApiClient(http, new TokenProvider(http,
            new UserSecretsStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "secrets.json")), options), options);

        Assert.Throws<InvalidOperationException>(() => client.ResolveSandboxUri("https://api.freeagent.com/v2/bills/1"));
        Assert.Throws<InvalidOperationException>(() => client.ResolveSandboxUri("https://example.com/v2/bills/1"));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            response(request);
    }
}
