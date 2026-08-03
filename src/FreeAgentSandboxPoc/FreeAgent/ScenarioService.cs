using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.FreeAgent;

public sealed record FixtureResource(string Kind, string Url, string Reference);
public sealed record FixtureManifest(
    string RunId,
    DateTimeOffset CreatedAt,
    string ApiHost,
    List<FixtureResource> Resources);

public sealed class ScenarioService(FreeAgentApiClient apiClient, FreeAgentService service)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<CommandResult> SeedAsync(bool confirmed, CancellationToken cancellationToken = default)
    {
        const string command = "scenarios seed";
        var runId = $"{MutationGuard.ReferencePrefix}{DateTimeOffset.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..44];
        if (!confirmed)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed,
                "No fixtures created. Repeat with --confirm to create one synthetic contact and two open POC bills.",
                new { runId });
        }

        var categories = await apiClient.GetAsync<CategoriesEnvelope>(command, "categories?sub_accounts=true", cancellationToken);
        if (!categories.IsSuccess) return categories.Error!;
        var category = categories.Value!.AdminExpensesCategories?.FirstOrDefault(candidate =>
            candidate.NominalCode is not null && !candidate.NominalCode.Contains('-', StringComparison.Ordinal));
        if (category is null)
        {
            return CommandResult.Failure(command, Outcome.BlockedBySandboxFixtureCapability,
                "No ordinary admin-expense category was available for fixture bills.");
        }

        var contactCreated = await apiClient.PostAsync<ContactEnvelope>(command, "contacts", new
        {
            contact = new { organisation_name = $"{runId} Supplier" }
        }, cancellationToken);
        if (!contactCreated.IsSuccess) return contactCreated.Error!;

        var resources = new List<FixtureResource>
        {
            new("contact", contactCreated.Value!.Contact.Url, runId)
        };
        try
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            for (var index = 1; index <= 2; index++)
            {
                var reference = $"{runId}-B{index}";
                var payload = new
                {
                    bill = new
                    {
                        contact = contactCreated.Value.Contact.Url,
                        reference,
                        dated_on = today.AddDays(-index).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        due_on = today.AddDays(28 - index).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        bill_items = new[]
                        {
                            new
                            {
                                category = category.Url,
                                description = $"Synthetic sandbox fixture {index}",
                                total_value = (120m + index).ToString(CultureInfo.InvariantCulture),
                                sales_tax_rate = "20.0"
                            }
                        }
                    }
                };
                var bill = await apiClient.PostAsync<BillEnvelope>(command, "bills", payload, cancellationToken);
                if (!bill.IsSuccess)
                {
                    var partial = new FixtureManifest(runId, DateTimeOffset.UtcNow,
                        "api.sandbox.freeagent.com", resources);
                    var partialPath = ArtifactPath($"fixture-{runId}-partial.json");
                    await WriteJsonAsync(partialPath, partial, cancellationToken);
                    return bill.Error! with
                    {
                        Details = new { recoveryManifest = Path.GetFullPath(partialPath), bill.Error!.Details }
                    };
                }
                resources.Add(new("bill", bill.Value!.Bill.Url, reference));
            }

            var manifest = new FixtureManifest(runId, DateTimeOffset.UtcNow,
                "api.sandbox.freeagent.com", resources);
            var path = ArtifactPath($"fixture-{runId}.json");
            await WriteJsonAsync(path, manifest, cancellationToken);
            return CommandResult.Success(command, "Synthetic contact and bills were created and recorded in a cleanup manifest.",
                new { manifest = Path.GetFullPath(path), category = new { category.Url, category.Description }, resources });
        }
        catch
        {
            // Preserve references already created in the exception path by writing a partial recovery manifest.
            var recovery = new FixtureManifest(runId, DateTimeOffset.UtcNow, "api.sandbox.freeagent.com", resources);
            await WriteJsonAsync(ArtifactPath($"fixture-{runId}-partial.json"), recovery, cancellationToken);
            throw;
        }
    }

    public async Task<CommandResult> RunAllAsync(string manifestPath, CancellationToken cancellationToken = default)
    {
        const string command = "scenarios run-all";
        var loaded = await LoadManifestAsync(command, manifestPath, cancellationToken);
        if (loaded.Error is not null) return loaded.Error;
        var observations = new List<object>();
        foreach (var bill in loaded.Manifest!.Resources.Where(resource => resource.Kind == "bill"))
        {
            var shown = await service.ShowBillAsync(bill.Url, cancellationToken);
            var suggestion = await service.InspectSuggestionAsync(bill.Url, cancellationToken);
            observations.Add(new
            {
                bill = bill.Url,
                read = new { shown.Outcome, shown.Summary, shown.Details },
                guess = new { suggestion.Outcome, suggestion.Summary, suggestion.Details }
            });
        }
        var report = new
        {
            loaded.Manifest.RunId,
            generatedAt = DateTimeOffset.UtcNow,
            note = "Focused mutation commands remain opt-in and confirmed; run-all performs safe fixture reads and guess discovery.",
            observations
        };
        var path = ArtifactPath($"report-{loaded.Manifest.RunId}-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.json");
        await WriteJsonAsync(path, report, cancellationToken);
        return CommandResult.Success(command, "Scenario observations completed and a JSON report was written.",
            new { report = Path.GetFullPath(path), observations });
    }

    public async Task<CommandResult> PrepareApprovedPaymentAsync(
        string manifestPath,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "scenarios prepare-approved-payment";
        var loaded = await LoadManifestAsync(command, manifestPath, cancellationToken);
        if (loaded.Error is not null) return loaded.Error;
        var manifest = loaded.Manifest!;
        var billResource = manifest.Resources.LastOrDefault(resource => resource.Kind == "bill");
        if (billResource is null)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed, "Manifest contains no bill fixture.");
        }
        var selected = await service.GetBillAsync(command, billResource.Url, cancellationToken);
        if (selected.Error is not null) return selected.Error;
        var guard = MutationGuard.RequirePocBill(command, selected.Bill!);
        if (guard is not null) return guard;
        var accounts = await apiClient.GetAsync<BankAccountsEnvelope>(command, "bank_accounts", cancellationToken);
        if (!accounts.IsSuccess) return accounts.Error!;
        var account = accounts.Value!.BankAccounts.SingleOrDefault(candidate =>
            candidate.Name == "InvoiceManager POC Synthetic Bank");
        if (account is null)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed,
                "The single expected synthetic bank account was not found.");
        }
        var proposal = new
        {
            bill = selected.Bill!.Url,
            selected.Bill.Reference,
            bankAccount = account.Url,
            grossValue = -selected.Bill.TotalValue,
            description = "IMFA POC recurring supplier payment"
        };
        var confirmGuard = MutationGuard.RequireConfirmation(command, confirmed, proposal);
        if (confirmGuard is not null) return confirmGuard;

        var created = await apiClient.PostAsync<ExplanationEnvelope>(command, "bank_transaction_explanations", new
        {
            bank_transaction_explanation = new
            {
                bank_account = account.Url,
                dated_on = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                gross_value = (-selected.Bill.TotalValue).ToString(CultureInfo.InvariantCulture),
                paid_bill = selected.Bill.Url,
                description = "IMFA POC recurring supplier payment"
            }
        }, cancellationToken);
        if (!created.IsSuccess) return created.Error!;
        var explanation = created.Value!.Explanation;
        if (string.IsNullOrWhiteSpace(explanation.Url) || string.IsNullOrWhiteSpace(explanation.BankTransaction))
        {
            return CommandResult.Failure(command, Outcome.VerificationFailed,
                "Approved payment response did not include explanation and transaction URLs.");
        }
        manifest.Resources.Add(new("explanation", explanation.Url, $"{manifest.RunId}-APPROVED"));
        manifest.Resources.Add(new("bank_transaction", explanation.BankTransaction, $"{manifest.RunId}-APPROVED"));
        await WriteJsonAsync(manifestPath, manifest, cancellationToken);

        var verified = await service.GetBillAsync(command, selected.Bill.Url, cancellationToken);
        if (verified.Error is not null) return verified.Error;
        return BillAnalysis.IsFullyPaid(verified.Bill!)
            ? CommandResult.Success(command, "Created an approved synthetic payment and verified the separate bill is fully paid.",
                new { explanation, bill = verified.Bill })
            : CommandResult.Failure(command, Outcome.VerificationFailed,
                "The approved explanation was created but the bill did not become consistently paid.",
                new { explanation, bill = verified.Bill });
    }

    public async Task<CommandResult> ImportGuessCandidateAsync(
        string manifestPath,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "scenarios import-guess-candidate";
        var loaded = await LoadManifestAsync(command, manifestPath, cancellationToken);
        if (loaded.Error is not null) return loaded.Error;
        var manifest = loaded.Manifest!;
        var billResource = manifest.Resources.FirstOrDefault(resource => resource.Kind == "bill");
        if (billResource is null)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed, "Manifest contains no bill fixture.");
        }
        var selected = await service.GetBillAsync(command, billResource.Url, cancellationToken);
        if (selected.Error is not null) return selected.Error;
        var guard = MutationGuard.RequirePocBill(command, selected.Bill!);
        if (guard is not null) return guard;
        var accounts = await apiClient.GetAsync<BankAccountsEnvelope>(command, "bank_accounts", cancellationToken);
        if (!accounts.IsSuccess) return accounts.Error!;
        var account = accounts.Value!.BankAccounts.SingleOrDefault(candidate =>
            candidate.Name == "InvoiceManager POC Synthetic Bank");
        if (account is null)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed,
                "The expected synthetic bank account was not found.");
        }
        var fitId = $"{manifest.RunId}-GUESS";
        var proposal = new
        {
            bill = selected.Bill!.Url,
            bankAccount = account.Url,
            amount = -selected.Bill.TotalValue,
            fitId,
            description = "IMFA POC recurring supplier payment"
        };
        var confirmGuard = MutationGuard.RequireConfirmation(command, confirmed, proposal);
        if (confirmGuard is not null) return confirmGuard;
        var resource = $"bank_transactions/statement?bank_account={Uri.EscapeDataString(account.Url)}";
        var imported = await apiClient.SendAsync<JsonElement>(command, HttpMethod.Post, resource, new
        {
            statement = new[]
            {
                new
                {
                    dated_on = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    amount = (-selected.Bill.TotalValue).ToString(CultureInfo.InvariantCulture),
                    description = "IMFA POC recurring supplier payment",
                    fitid = fitId,
                    transaction_type = "PAYMENT"
                }
            }
        }, cancellationToken, allowEmptyBody: true);
        if (!imported.IsSuccess) return imported.Error!;

        BankTransactionWire? transaction = null;
        for (var attempt = 0; attempt < 5 && transaction is null; attempt++)
        {
            var listed = await apiClient.GetAsync<BankTransactionsEnvelope>(command,
                $"bank_transactions?bank_account={Uri.EscapeDataString(account.Url)}&last_uploaded=true", cancellationToken);
            if (!listed.IsSuccess) return listed.Error!;
            transaction = listed.Value!.BankTransactions.SingleOrDefault(candidate => candidate.TransactionId == fitId);
            if (transaction is null) await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
        if (transaction is null)
        {
            return CommandResult.Failure(command, Outcome.VerificationFailed,
                "Statement upload returned success, but the unique imported transaction could not be found.");
        }
        manifest.Resources.Add(new("bank_transaction", transaction.Url, $"{manifest.RunId}-GUESS"));
        await WriteJsonAsync(manifestPath, manifest, cancellationToken);

        BankTransactionExplanationWire? guess = null;
        for (var attempt = 0; attempt < 10 && guess is null; attempt++)
        {
            var explanations = await apiClient.GetAsync<ExplanationsEnvelope>(command,
                $"bank_transaction_explanations?bank_account={Uri.EscapeDataString(account.Url)}", cancellationToken);
            if (!explanations.IsSuccess) return explanations.Error!;
            guess = explanations.Value!.Explanations.SingleOrDefault(candidate =>
                candidate.BankTransaction == transaction.Url && candidate.MarkedForReview && candidate.PaidBill == selected.Bill.Url);
            if (guess is null) await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
        if (guess is null)
        {
            return CommandResult.Failure(command, Outcome.BlockedBySandboxFixtureCapability,
                "The imported synthetic transaction remained unexplained; FreeAgent did not create a genuine bill-payment Guess.",
                transaction);
        }
        manifest.Resources.Add(new("explanation", guess.Url, $"{manifest.RunId}-GUESS"));
        await WriteJsonAsync(manifestPath, manifest, cancellationToken);
        return CommandResult.Success(command, "A genuine unapproved guessed bill payment was created and recorded.",
            new { transaction, guess });
    }

    public async Task<CommandResult> CleanupAsync(
        string manifestPath,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "scenarios cleanup";
        var loaded = await LoadManifestAsync(command, manifestPath, cancellationToken);
        if (loaded.Error is not null) return loaded.Error;
        var manifest = loaded.Manifest!;
        var invalid = manifest.Resources.FirstOrDefault(resource =>
            !resource.Reference.StartsWith(manifest.RunId, StringComparison.Ordinal) ||
            !resource.Url.StartsWith("https://api.sandbox.freeagent.com/v2/", StringComparison.Ordinal));
        if (invalid is not null)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed,
                "Manifest contains a resource outside its run ID or the sandbox host; cleanup refused.", invalid);
        }
        if (!confirmed)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed,
                "No resources deleted. Review the dependency-ordered plan and repeat with --confirm.",
                CreateCleanupPlan(manifest.Resources));
        }

        var removed = new List<object>();
        foreach (var resource in CreateCleanupPlan(manifest.Resources))
        {
            var response = await apiClient.DeleteAsync(command, resource.Url, cancellationToken);
            if (!response.IsSuccess && response.Error!.Outcome != Outcome.NotFound)
            {
                return response.Error;
            }
            removed.Add(new { resource.Kind, resource.Url, outcome = response.IsSuccess ? "deleted" : "already absent" });
        }
        return CommandResult.Success(command, "Manifest-bound fixture resources were removed.", removed);
    }

    public async Task<CommandResult> ProbeAccountLockAsync(
        string manifestPath,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "scenarios probe-account-lock";
        var loaded = await LoadManifestAsync(command, manifestPath, cancellationToken);
        if (loaded.Error is not null) return loaded.Error;
        var billResource = loaded.Manifest!.Resources.FirstOrDefault(resource => resource.Kind == "bill");
        if (billResource is null)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed, "Manifest contains no bill fixture.");
        }
        var selected = await service.GetBillAsync(command, billResource.Url, cancellationToken);
        if (selected.Error is not null) return selected.Error;
        var guard = MutationGuard.RequirePocBill(command, selected.Bill!);
        if (guard is not null) return guard;
        var locks = await apiClient.GetAsync<AccountLocksEnvelope>(command, "account_locks", cancellationToken);
        if (!locks.IsSuccess) return locks.Error!;
        if (locks.Value!.AccountLocks.Any(accountLock => accountLock.UserLock))
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed,
                "A user account lock already exists; the POC will not alter it.", locks.Value.AccountLocks);
        }
        var lockDate = selected.Bill!.DatedOn;
        if (locks.Value.EarliestLockDate is null || locks.Value.LatestLockDate is null ||
            lockDate < locks.Value.EarliestLockDate || lockDate > locks.Value.LatestLockDate)
        {
            return CommandResult.Failure(command, Outcome.BlockedBySandboxFixtureCapability,
                "The POC bill date is outside FreeAgent's permitted user-lock range.",
                new { lockDate, locks.Value.EarliestLockDate, locks.Value.LatestLockDate });
        }
        var proposal = new
        {
            bill = selected.Bill.Url,
            lockDate,
            attemptedDate = lockDate.AddDays(-1),
            guarantee = "The user lock is removed in a finally block."
        };
        var confirmGuard = MutationGuard.RequireConfirmation(command, confirmed, proposal);
        if (confirmGuard is not null) return confirmGuard;

        ApiResponse<BillEnvelope>? attemptedUpdate = null;
        CommandResult? unlockError = null;
        try
        {
            var locked = await apiClient.SendAsync<JsonElement>(command, HttpMethod.Put, "account_locks",
                new { account_lock = new { locked_to_date = lockDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) } },
                cancellationToken, allowEmptyBody: true);
            if (!locked.IsSuccess) return locked.Error!;
            attemptedUpdate = await apiClient.PutAsync<BillEnvelope>(command, selected.Bill.Url,
                new { bill = new { dated_on = lockDate.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) } },
                cancellationToken);
        }
        finally
        {
            var unlocked = await apiClient.SendAsync<JsonElement>(command, HttpMethod.Delete, "account_locks", null,
                cancellationToken, allowEmptyBody: true);
            if (!unlocked.IsSuccess) unlockError = unlocked.Error;
        }
        if (unlockError is not null)
        {
            return CommandResult.Failure(command, Outcome.VerificationFailed,
                "The account-lock probe completed but automatic unlock failed; remove the user lock in FreeAgent immediately.",
                unlockError);
        }
        var afterLocks = await apiClient.GetAsync<AccountLocksEnvelope>(command, "account_locks", cancellationToken);
        if (!afterLocks.IsSuccess) return afterLocks.Error!;
        if (afterLocks.Value!.AccountLocks.Any(accountLock => accountLock.UserLock))
        {
            return CommandResult.Failure(command, Outcome.VerificationFailed,
                "The user account lock still appears after deletion; remove it in FreeAgent immediately.");
        }
        return attemptedUpdate is not null && !attemptedUpdate.IsSuccess
            ? CommandResult.Success(command, "Locked-period mutation was rejected and the temporary user lock was removed.",
                new { proposal, rejection = attemptedUpdate.Error })
            : CommandResult.Failure(command, Outcome.VerificationFailed,
                "FreeAgent allowed the locked-period mutation unexpectedly; the temporary user lock was still removed.",
                new { proposal, response = attemptedUpdate?.Value });
    }

    private static async Task<(FixtureManifest? Manifest, CommandResult? Error)> LoadManifestAsync(
        string command,
        string path,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return (null, CommandResult.Failure(command, Outcome.ValidationFailed, "Fixture manifest does not exist."));
        }
        try
        {
            await using var stream = File.OpenRead(path);
            var manifest = await JsonSerializer.DeserializeAsync<FixtureManifest>(stream, JsonOptions, cancellationToken);
            if (manifest is null || manifest.ApiHost != "api.sandbox.freeagent.com" ||
                !manifest.RunId.StartsWith(MutationGuard.ReferencePrefix, StringComparison.Ordinal))
            {
                return (null, CommandResult.Failure(command, Outcome.PreconditionFailed,
                    "Fixture manifest is invalid or is not bound to the FreeAgent sandbox."));
            }
            return (manifest, null);
        }
        catch (JsonException exception)
        {
            return (null, CommandResult.Failure(command, Outcome.DeserialisationFailed,
                "Fixture manifest is not valid JSON.", new { exception.Message }));
        }
    }

    private static string ArtifactPath(string fileName)
    {
        var directory = Path.Combine(FindRepositoryRoot(), "artifacts");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, fileName);
    }

    private static int CleanupOrder(FixtureResource resource) => resource.Kind switch
    {
        "explanation" => 0,
        "bank_transaction" => 1,
        "bill" => 2,
        "contact" => 3,
        _ => 4
    };

    public static IReadOnlyList<FixtureResource> CreateCleanupPlan(IEnumerable<FixtureResource> resources) =>
        resources.OrderBy(CleanupOrder).ToList();

    private static string FindRepositoryRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var candidate = new DirectoryInfo(start);
            while (candidate is not null)
            {
                if (File.Exists(Path.Combine(candidate.FullName, "PLAN.md")) &&
                    Directory.Exists(Path.Combine(candidate.FullName, "src", "FreeAgentSandboxPoc")))
                {
                    return candidate.FullName;
                }
                candidate = candidate.Parent;
            }
        }
        throw new InvalidOperationException("Could not locate the POC repository root for artifact output.");
    }

    private static async Task WriteJsonAsync(string path, object value, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporaryPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(stream, value, JsonOptions, cancellationToken);
            }
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
