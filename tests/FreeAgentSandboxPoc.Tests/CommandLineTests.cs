using FreeAgentSandboxPoc.Commands;

namespace FreeAgentSandboxPoc.Tests;

public sealed class CommandLineTests
{
    [Fact]
    public void ParsesIsoDatesInvariantDecimalsAndFlags()
    {
        var line = CommandLine.Parse([
            "bills", "find", "--from", "2026-08-03", "--min-total=12.34", "--confirm"]);

        Assert.True(line.TryDate("from", out var date));
        Assert.Equal(new DateOnly(2026, 8, 3), date);
        Assert.True(line.TryDecimal("min-total", out var amount));
        Assert.Equal(12.34m, amount);
        Assert.True(line.Has("confirm"));
        Assert.Null(line.Get("confirm"));
    }

    [Fact]
    public void RejectsCultureSpecificDateAndDecimalFormats()
    {
        var line = CommandLine.Parse(["--date", "03/08/2026", "--amount", "12,34"]);

        Assert.False(line.TryDate("date", out _));
        Assert.False(line.TryDecimal("amount", out _));
    }
}
