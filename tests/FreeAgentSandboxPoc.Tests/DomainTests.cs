using FreeAgentSandboxPoc.FreeAgent;
using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.Tests;

public sealed class DomainTests
{
    [Fact]
    public void ContactNamePrefersOrganisationThenPerson()
    {
        var organisation = new ContactWire("url", "  Acme Ltd  ", "Ada", "Lovelace", "Active");
        var person = new ContactWire("url", null, "Ada", "Lovelace", "Active");

        Assert.Equal("Acme Ltd", organisation.DisplayName);
        Assert.Equal("Ada Lovelace", person.DisplayName);
    }

    [Fact]
    public void BillFilterAppliesAmountAndReferenceTogether()
    {
        var bills = new[]
        {
            Bill("IMFA-POC-ONE", 100m),
            Bill("IMFA-POC-TWO", 200m),
            Bill("OTHER", 150m)
        };

        var result = BillAnalysis.Filter(bills, 90m, 175m, "POC");

        Assert.Single(result);
        Assert.Equal("IMFA-POC-ONE", result[0].Reference);
    }

    [Fact]
    public void PaidStateRequiresConsistentStatusDueValueAndPaidDate()
    {
        var paid = Bill("IMFA-POC-PAID", 100m) with
        {
            Status = "Paid", DueValue = 0m, PaidValue = 100m, PaidOn = new DateOnly(2026, 8, 3)
        };
        var inconsistent = paid with { DueValue = 10m };

        Assert.True(BillAnalysis.IsFullyPaid(paid));
        Assert.Null(BillAnalysis.Inconsistency(paid));
        Assert.False(BillAnalysis.IsFullyPaid(inconsistent));
        Assert.NotNull(BillAnalysis.Inconsistency(inconsistent));
    }

    [Fact]
    public void ItemOwnershipNeverSelectsAnItemFromAnotherBill()
    {
        var bill = Bill("IMFA-POC-ONE", 100m) with
        {
            BillItems = [new BillItemWire("https://api.sandbox.freeagent.com/v2/bill_items/1", null, null,
                "item", 1m, null, 100m, null, null, null, null)]
        };

        var result = BillAnalysis.ValidateItemOwnership("test", bill,
            "https://api.sandbox.freeagent.com/v2/bill_items/2");

        Assert.Equal(Outcome.PreconditionFailed, result.Outcome);
    }

    [Fact]
    public void EveryOutcomeHasAStableDistinctExitCode()
    {
        var codes = Enum.GetValues<Outcome>().Select(outcome => outcome.ExitCode()).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.Equal(0, Outcome.Succeeded.ExitCode());
    }

    [Fact]
    public void CleanupPlanUsesDependencyOrder()
    {
        var resources = new[]
        {
            new FixtureResource("contact", "contact", "run"),
            new FixtureResource("bill", "bill", "run-bill"),
            new FixtureResource("bank_transaction", "transaction", "run-transaction"),
            new FixtureResource("explanation", "explanation", "run-explanation")
        };

        var plan = ScenarioService.CreateCleanupPlan(resources);

        Assert.Equal(["explanation", "bank_transaction", "bill", "contact"],
            plan.Select(resource => resource.Kind));
    }

    private static BillWire Bill(string reference, decimal total) => new(
        $"https://api.sandbox.freeagent.com/v2/bills/{reference}",
        "https://api.sandbox.freeagent.com/v2/contacts/1",
        reference,
        new DateOnly(2026, 8, 1),
        new DateOnly(2026, 8, 31),
        null,
        "GBP",
        total,
        0m,
        total,
        total,
        0m,
        "Open",
        null,
        []);
}
