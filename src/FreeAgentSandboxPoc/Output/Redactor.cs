using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace FreeAgentSandboxPoc.Output;

public static partial class Redactor
{
    private static readonly HashSet<string> SensitiveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "access_token", "refresh_token", "client_secret", "authorization", "code", "data"
    };

    public static string BoundedBody(string value, int maximumLength = 2048)
    {
        var redacted = RedactJson(value);
        return redacted.Length <= maximumLength ? redacted : string.Concat(redacted.AsSpan(0, maximumLength), "…");
    }

    public static string RedactJson(string value)
    {
        try
        {
            var node = JsonNode.Parse(value);
            RedactNode(node);
            return node?.ToJsonString() ?? string.Empty;
        }
        catch (JsonException)
        {
            return BearerRegex().Replace(value, "Bearer [REDACTED]");
        }
    }

    private static void RedactNode(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            foreach (var pair in obj.ToList())
            {
                if (SensitiveNames.Contains(pair.Key))
                {
                    obj[pair.Key] = "[REDACTED]";
                }
                else
                {
                    RedactNode(pair.Value);
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var child in array)
            {
                RedactNode(child);
            }
        }
    }

    [GeneratedRegex("Bearer\\s+[^\\s\"']+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerRegex();
}
