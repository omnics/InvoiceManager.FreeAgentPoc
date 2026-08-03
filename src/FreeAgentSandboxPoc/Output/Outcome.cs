namespace FreeAgentSandboxPoc.Output;

public enum Outcome
{
    Succeeded,
    ValidationFailed,
    AuthenticationFailed,
    PermissionDenied,
    NotFound,
    AmbiguousMatch,
    PreconditionFailed,
    RejectedByFreeAgent,
    RateLimited,
    TransportFailed,
    DeserialisationFailed,
    InconsistentRemoteState,
    VerificationFailed,
    BlockedBySandboxFixtureCapability,
    NotRun
}

public static class OutcomeExtensions
{
    public static int ExitCode(this Outcome outcome) => outcome switch
    {
        Outcome.Succeeded => 0,
        Outcome.ValidationFailed => 2,
        Outcome.AuthenticationFailed => 3,
        Outcome.PermissionDenied => 4,
        Outcome.NotFound => 5,
        Outcome.AmbiguousMatch => 6,
        Outcome.PreconditionFailed => 7,
        Outcome.RejectedByFreeAgent => 8,
        Outcome.RateLimited => 9,
        Outcome.TransportFailed => 10,
        Outcome.DeserialisationFailed => 11,
        Outcome.InconsistentRemoteState => 12,
        Outcome.VerificationFailed => 13,
        Outcome.BlockedBySandboxFixtureCapability => 14,
        Outcome.NotRun => 15,
        _ => 1
    };
}
