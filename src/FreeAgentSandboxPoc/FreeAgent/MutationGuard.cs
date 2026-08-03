using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.FreeAgent;

public static class MutationGuard
{
    public const string ReferencePrefix = "IMFA-POC-";

    public static CommandResult? RequireConfirmation(string command, bool confirmed, object proposal)
    {
        return confirmed ? null : CommandResult.Failure(command, Outcome.PreconditionFailed,
            "Mutation not performed. Review the proposal and repeat with --confirm.", proposal);
    }

    public static CommandResult? RequirePocBill(string command, BillWire bill)
    {
        return bill.Reference.StartsWith(ReferencePrefix, StringComparison.Ordinal)
            ? null
            : CommandResult.Failure(command, Outcome.PreconditionFailed,
                $"Refusing to mutate a bill whose reference does not begin with {ReferencePrefix}.",
                new { bill.Url, bill.Reference });
    }
}
