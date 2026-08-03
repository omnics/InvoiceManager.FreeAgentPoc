using System.Text.Json;
using System.Text.Json.Serialization;

namespace FreeAgentSandboxPoc.Output;

public sealed class ConsoleResultWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    static ConsoleResultWriter()
    {
        JsonOptions.Converters.Add(new JsonStringEnumConverter());
    }

    public void Write(CommandResult result)
    {
        Console.WriteLine(result.Summary);
        Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
    }
}
