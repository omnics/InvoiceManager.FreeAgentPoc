using System.Net;

namespace FreeAgentSandboxPoc.Output;

public sealed record RequestEvidence(string? Method, string? Uri, object? BodySummary = null);

public sealed record ResponseEvidence(
    int? Status,
    string? Reason,
    IReadOnlyDictionary<string, string>? Headers = null,
    object? Error = null);

public sealed record CommandResult(
    string Command,
    Outcome Outcome,
    string Summary,
    Guid OperationId,
    RequestEvidence? Request = null,
    ResponseEvidence? Response = null,
    object? Details = null)
{
    public int ExitCode => Outcome.ExitCode();

    public static CommandResult Success(string command, string summary, object? details = null) =>
        new(command, Outcome.Succeeded, summary, Guid.NewGuid(), Details: details);

    public static CommandResult Failure(string command, Outcome outcome, string summary, object? details = null) =>
        new(command, outcome, summary, Guid.NewGuid(), Details: details);

    public static CommandResult FromHttp(
        string command,
        HttpMethod method,
        Uri uri,
        HttpStatusCode status,
        string? reason,
        IReadOnlyDictionary<string, string> headers,
        object? error) => new(
            command,
            MapStatus(status),
            $"FreeAgent rejected {method} {uri.AbsolutePath} with {(int)status} {reason}.",
            Guid.NewGuid(),
            new(method.Method, uri.GetLeftPart(UriPartial.Path)),
            new((int)status, reason, headers, error));

    private static Outcome MapStatus(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => Outcome.AuthenticationFailed,
        HttpStatusCode.Forbidden => Outcome.PermissionDenied,
        HttpStatusCode.NotFound => Outcome.NotFound,
        HttpStatusCode.Conflict => Outcome.PreconditionFailed,
        HttpStatusCode.TooManyRequests => Outcome.RateLimited,
        HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => Outcome.RejectedByFreeAgent,
        _ => Outcome.RejectedByFreeAgent
    };
}
