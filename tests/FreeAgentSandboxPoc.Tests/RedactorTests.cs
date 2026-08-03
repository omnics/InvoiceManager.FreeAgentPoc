using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.Tests;

public sealed class RedactorTests
{
    [Fact]
    public void RedactsNestedSecretsAndAttachmentData()
    {
        const string input = """
            {"access_token":"a","nested":{"refresh_token":"r","data":"base64"},"safe":"visible"}
            """;

        var output = Redactor.RedactJson(input);

        Assert.DoesNotContain("base64", output);
        Assert.DoesNotContain("\"a\"", output);
        Assert.DoesNotContain("\"r\"", output);
        Assert.Contains("visible", output);
        Assert.Contains("[REDACTED]", output);
    }

    [Fact]
    public void BoundsNonJsonErrorBodiesAndRedactsBearerTokens()
    {
        var output = Redactor.BoundedBody($"Authorization: Bearer super-secret {new string('x', 100)}", 50);

        Assert.DoesNotContain("super-secret", output);
        Assert.True(output.Length <= 51);
    }
}
