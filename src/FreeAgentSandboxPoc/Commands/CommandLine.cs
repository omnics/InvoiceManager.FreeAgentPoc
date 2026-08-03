using System.Globalization;

namespace FreeAgentSandboxPoc.Commands;

public sealed class CommandLine
{
    private readonly Dictionary<string, string?> _options = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<string> Positionals { get; }

    private CommandLine(List<string> positionals) => Positionals = positionals;

    public static CommandLine Parse(string[] args)
    {
        var positionals = new List<string>();
        var result = new CommandLine(positionals);
        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                positionals.Add(arg);
                continue;
            }

            var equals = arg.IndexOf('=');
            if (equals > 2)
            {
                result._options[arg[2..equals]] = arg[(equals + 1)..];
            }
            else if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                result._options[arg[2..]] = args[++index];
            }
            else
            {
                result._options[arg[2..]] = null;
            }
        }
        return result;
    }

    public bool Has(string name) => _options.ContainsKey(name);
    public string? Get(string name) => _options.TryGetValue(name, out var value) ? value : null;

    public bool TryDate(string name, out DateOnly value) =>
        DateOnly.TryParseExact(Get(name), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    public bool TryDecimal(string name, out decimal value) =>
        decimal.TryParse(Get(name), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value);
}
