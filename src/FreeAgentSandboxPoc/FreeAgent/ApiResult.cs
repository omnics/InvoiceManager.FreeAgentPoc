using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.FreeAgent;

public sealed record ApiResponse<T>(
    T? Value,
    CommandResult? Error,
    Uri RequestUri,
    int? StatusCode = null,
    Uri? Location = null)
{
    public bool IsSuccess => Error is null && Value is not null;

    public static ApiResponse<T> Success(T value, Uri requestUri, int statusCode, Uri? location = null) =>
        new(value, null, requestUri, statusCode, location);

    public static ApiResponse<T> Failure(CommandResult error, Uri requestUri, int? statusCode = null) =>
        new(default, error, requestUri, statusCode);
}
