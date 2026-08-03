using FreeAgentSandboxPoc.FreeAgent;

namespace FreeAgentSandboxPoc.Tests;

public sealed class OAuthSupportTests
{
    [Fact]
    public void AuthorizationUriUsesSandboxCallbackAndState()
    {
        var options = new FreeAgentOptions(
            FreeAgentOptions.SandboxApiBase,
            FreeAgentOptions.SandboxAuthorizationEndpoint,
            FreeAgentOptions.SandboxTokenEndpoint,
            FreeAgentOptions.LoopbackRedirect,
            "client-id", "secret", null);

        var uri = OAuthSupport.BuildAuthorizationUri(options, "expected-state");

        Assert.Equal("api.sandbox.freeagent.com", uri.Host);
        Assert.Equal("client-id", OAuthSupport.QueryValue(uri, "client_id"));
        Assert.Equal(FreeAgentOptions.LoopbackRedirect.AbsoluteUri, OAuthSupport.QueryValue(uri, "redirect_uri"));
        Assert.Equal("expected-state", OAuthSupport.QueryValue(uri, "state"));
        Assert.Equal("code", OAuthSupport.QueryValue(uri, "response_type"));
    }

    [Fact]
    public void StateComparisonRejectsMissingOrDifferentValues()
    {
        Assert.True(OAuthSupport.FixedTimeStateEquals("same", "same"));
        Assert.False(OAuthSupport.FixedTimeStateEquals("same", "different"));
        Assert.False(OAuthSupport.FixedTimeStateEquals("same", null));
    }

    [Fact]
    public void StateIsUrlSafeAndUnpredictableLength()
    {
        var first = OAuthSupport.CreateState();
        var second = OAuthSupport.CreateState();

        Assert.NotEqual(first, second);
        Assert.DoesNotContain('+', first);
        Assert.DoesNotContain('/', first);
        Assert.DoesNotContain('=', first);
        Assert.True(first.Length >= 40);
    }
}
