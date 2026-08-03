using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.FreeAgent;

public static class BillAnalysis
{
    public static bool IsFullyPaid(BillWire bill) =>
        bill.TotalValue != 0m && bill.DueValue == 0m &&
        bill.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase) && bill.PaidOn is not null;

    public static string? Inconsistency(BillWire bill)
    {
        var statusPaid = bill.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase);
        if (statusPaid && (bill.DueValue != 0m || bill.PaidOn is null))
        {
            return "Paid status conflicts with due value or paid_on.";
        }
        if (!statusPaid && bill.TotalValue != 0m && bill.DueValue == 0m && bill.PaidOn is not null)
        {
            return "A non-paid status conflicts with zero due value and paid_on.";
        }
        return null;
    }

    public static IReadOnlyList<BillWire> Filter(
        IEnumerable<BillWire> bills,
        decimal? minimum,
        decimal? maximum,
        string? reference)
    {
        var query = bills;
        if (minimum is not null) query = query.Where(bill => bill.TotalValue >= minimum);
        if (maximum is not null) query = query.Where(bill => bill.TotalValue <= maximum);
        if (!string.IsNullOrWhiteSpace(reference))
        {
            query = query.Where(bill => bill.Reference.Contains(reference, StringComparison.OrdinalIgnoreCase));
        }
        return query.ToList();
    }

    public static CommandResult ValidateItemOwnership(string command, BillWire bill, string itemUrl)
    {
        var item = bill.BillItems?.SingleOrDefault(candidate => candidate.Url.Equals(itemUrl, StringComparison.Ordinal));
        return item is null
            ? CommandResult.Failure(command, Outcome.PreconditionFailed,
                "The selected bill item does not belong to the selected bill.")
            : CommandResult.Success(command, "Bill item ownership verified.", item);
    }
}
