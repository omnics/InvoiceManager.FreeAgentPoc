using System.Text.Json;

namespace FreeAgentSandboxPoc.FreeAgent;

public sealed class UserSecretsStore
{
    public const string UserSecretsId = "InvoiceManager-FreeAgentSandboxPoc-019fc89d";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string FilePath { get; }

    public UserSecretsStore(string? filePath = null)
    {
        FilePath = filePath ?? ResolveDefaultPath();
    }

    public async Task<Dictionary<string, string?>> ReadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(FilePath))
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }

        await using var stream = File.OpenRead(FilePath);
        var values = await JsonSerializer.DeserializeAsync<Dictionary<string, string?>>(stream, cancellationToken: cancellationToken);
        return new(values ?? [], StringComparer.OrdinalIgnoreCase);
    }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        var values = await ReadAsync(cancellationToken);
        values[key] = value;
        await WriteAsync(values, cancellationToken);
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        var values = await ReadAsync(cancellationToken);
        if (values.Remove(key))
        {
            await WriteAsync(values, cancellationToken);
        }
    }

    private async Task WriteAsync(Dictionary<string, string?> values, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(FilePath)
            ?? throw new InvalidOperationException("The user-secrets path has no directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(FilePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, values, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static string ResolveDefaultPath()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "UserSecrets", UserSecretsId, "secrets.json");
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".microsoft", "usersecrets", UserSecretsId, "secrets.json");
    }
}
