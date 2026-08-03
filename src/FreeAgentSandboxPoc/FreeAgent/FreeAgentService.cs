using System.Globalization;
using System.Text.Json;
using FreeAgentSandboxPoc.Output;

namespace FreeAgentSandboxPoc.FreeAgent;

public sealed class FreeAgentService(FreeAgentApiClient apiClient)
{
    public async Task<CommandResult> ListContactsAsync(CancellationToken cancellationToken = default)
    {
        const string command = "contacts list";
        var response = await apiClient.GetAsync<ContactsEnvelope>(command, "contacts?view=active", cancellationToken);
        return response.IsSuccess
            ? CommandResult.Success(command, $"Found {response.Value!.Contacts.Count} active contacts.",
                response.Value.Contacts.Select(contact => new { contact.Url, name = contact.DisplayName, contact.Status }))
            : response.Error!;
    }

    public async Task<CommandResult> ListCategoriesAsync(CancellationToken cancellationToken = default)
    {
        const string command = "categories list";
        var response = await apiClient.GetAsync<CategoriesEnvelope>(command, "categories?sub_accounts=true", cancellationToken);
        return response.IsSuccess
            ? CommandResult.Success(command, $"Found {response.Value!.Categories.Count} categories.", response.Value.Categories)
            : response.Error!;
    }

    public async Task<CommandResult> ListBankAccountsAsync(CancellationToken cancellationToken = default)
    {
        const string command = "bank-accounts list";
        var response = await apiClient.GetAsync<BankAccountsEnvelope>(command, "bank_accounts", cancellationToken);
        return response.IsSuccess
            ? CommandResult.Success(command, $"Found {response.Value!.BankAccounts.Count} bank accounts.", response.Value.BankAccounts)
            : response.Error!;
    }

    public async Task<CommandResult> FindBillsAsync(
        DateOnly? from,
        DateOnly? to,
        string? contact,
        decimal? minimum,
        decimal? maximum,
        string? reference,
        string? view,
        CancellationToken cancellationToken = default)
    {
        const string command = "bills find";
        if (from > to || minimum > maximum)
        {
            return CommandResult.Failure(command, Outcome.ValidationFailed,
                "The beginning of a range must not be after its end.");
        }

        var query = new Dictionary<string, string?>
        {
            ["nested_bill_items"] = "true",
            ["from_date"] = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["to_date"] = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["contact"] = contact is null ? null : NormalizeResource("contacts", contact),
            ["view"] = view
        };
        var pages = await GetAllPagesAsync<BillsEnvelope, BillWire>(command, "bills", query,
            envelope => envelope.Bills, cancellationToken);
        if (pages.Error is not null) return pages.Error;
        var matches = BillAnalysis.Filter(pages.Items, minimum, maximum, reference);
        return CommandResult.Success(command, $"Found {matches.Count} matching bills.", matches.Select(SummarizeBill));
    }

    public async Task<(BillWire? Bill, CommandResult? Error)> GetBillAsync(
        string command,
        string bill,
        CancellationToken cancellationToken = default)
    {
        var resource = NormalizeResource("bills", bill);
        var response = await apiClient.GetAsync<BillEnvelope>(command, resource, cancellationToken);
        return response.IsSuccess ? (response.Value!.Bill, null) : (null, response.Error);
    }

    public async Task<CommandResult> ShowBillAsync(string bill, CancellationToken cancellationToken = default)
    {
        const string command = "bills show";
        var result = await GetBillAsync(command, bill, cancellationToken);
        if (result.Error is not null) return result.Error;
        var contact = await apiClient.GetAsync<JsonElement>(command, result.Bill!.Contact, cancellationToken);
        string? contactName = null;
        if (contact.IsSuccess && contact.Value.TryGetProperty("contact", out var contactNode))
        {
            var wire = contactNode.Deserialize<ContactWire>(new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
            });
            contactName = wire?.DisplayName;
        }
        var inconsistency = BillAnalysis.Inconsistency(result.Bill);
        return inconsistency is null
            ? CommandResult.Success(command, $"Bill {result.Bill.Reference} retrieved.",
                new { contactName, bill = SummarizeBill(result.Bill) })
            : CommandResult.Failure(command, Outcome.InconsistentRemoteState, inconsistency,
                new { contactName, bill = SummarizeBill(result.Bill) });
    }

    public async Task<CommandResult> CreateBillAsync(
        string contact,
        string category,
        string reference,
        DateOnly datedOn,
        DateOnly dueOn,
        decimal amount,
        string description,
        decimal? taxRate,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "bills create";
        if (!reference.StartsWith(MutationGuard.ReferencePrefix, StringComparison.Ordinal) || amount == 0m || dueOn < datedOn)
        {
            return CommandResult.Failure(command, Outcome.ValidationFailed,
                $"Reference must begin with {MutationGuard.ReferencePrefix}, amount must be non-zero, and due date must not precede bill date.");
        }
        var proposal = new { contact, category, reference, datedOn, dueOn, amount, description, taxRate };
        var guard = MutationGuard.RequireConfirmation(command, confirmed, proposal);
        if (guard is not null) return guard;

        var payload = new
        {
            bill = new
            {
                contact = NormalizeResource("contacts", contact),
                reference,
                dated_on = datedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                due_on = dueOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                bill_items = new[]
                {
                    new
                    {
                        category = NormalizeResource("categories", category),
                        description,
                        total_value = amount.ToString(CultureInfo.InvariantCulture),
                        sales_tax_rate = taxRate?.ToString(CultureInfo.InvariantCulture)
                    }
                }
            }
        };
        var created = await apiClient.PostAsync<BillEnvelope>(command, "bills", payload, cancellationToken);
        if (!created.IsSuccess) return created.Error!;
        if (created.StatusCode != 201)
        {
            return CommandResult.Failure(command, Outcome.VerificationFailed,
                $"Expected 201 Created but received {created.StatusCode}.");
        }
        var verified = await GetBillAsync(command, created.Value!.Bill.Url, cancellationToken);
        if (verified.Error is not null) return verified.Error;
        var ok = verified.Bill!.Reference == reference && verified.Bill.DatedOn == datedOn && verified.Bill.TotalValue == amount;
        return ok
            ? CommandResult.Success(command, $"Created and verified bill {reference}.", SummarizeBill(verified.Bill))
            : CommandResult.Failure(command, Outcome.VerificationFailed,
                "The created bill did not match the requested values.", new { requested = proposal, actual = SummarizeBill(verified.Bill) });
    }

    public async Task<CommandResult> SetBillDateAsync(
        string bill,
        DateOnly date,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "bills set-date";
        var before = await GetBillAsync(command, bill, cancellationToken);
        if (before.Error is not null) return before.Error;
        var pocGuard = MutationGuard.RequirePocBill(command, before.Bill!);
        if (pocGuard is not null) return pocGuard;
        var proposal = new { before = SummarizeBill(before.Bill!), after = new { datedOn = date } };
        var confirmGuard = MutationGuard.RequireConfirmation(command, confirmed, proposal);
        if (confirmGuard is not null) return confirmGuard;
        var updated = await apiClient.PutAsync<BillEnvelope>(command, before.Bill!.Url,
            new { bill = new { dated_on = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) } }, cancellationToken);
        if (!updated.IsSuccess) return updated.Error!;
        var after = await GetBillAsync(command, before.Bill.Url, cancellationToken);
        if (after.Error is not null) return after.Error;
        var itemsUnchanged = before.Bill.BillItems?.Select(item => item.Url).SequenceEqual(
            after.Bill!.BillItems?.Select(item => item.Url) ?? []) ?? after.Bill!.BillItems is null;
        return after.Bill!.DatedOn == date && itemsUnchanged
            ? CommandResult.Success(command, "Bill date changed and bill-item identity remained unchanged.",
                new { before = SummarizeBill(before.Bill), after = SummarizeBill(after.Bill) })
            : CommandResult.Failure(command, Outcome.VerificationFailed,
                "Bill date verification failed.", new { before = SummarizeBill(before.Bill), after = SummarizeBill(after.Bill) });
    }

    public async Task<CommandResult> SetBillAmountAsync(
        string bill,
        string item,
        decimal amount,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "bills set-amount";
        if (amount <= 0m || decimal.Round(amount, 2) != amount)
        {
            return CommandResult.Failure(command, Outcome.ValidationFailed,
                "Amount must be positive and have no more than two decimal places.");
        }
        var before = await GetBillAsync(command, bill, cancellationToken);
        if (before.Error is not null) return before.Error;
        var pocGuard = MutationGuard.RequirePocBill(command, before.Bill!);
        if (pocGuard is not null) return pocGuard;
        var itemUrl = NormalizeResource("bill_items", item);
        var ownership = BillAnalysis.ValidateItemOwnership(command, before.Bill!, itemUrl);
        if (ownership.Outcome != Outcome.Succeeded) return ownership;
        var proposal = new { before = SummarizeBill(before.Bill!), item = itemUrl, newAmount = amount };
        var confirmGuard = MutationGuard.RequireConfirmation(command, confirmed, proposal);
        if (confirmGuard is not null) return confirmGuard;
        var payload = new
        {
            bill = new
            {
                bill_items = new[] { new { url = itemUrl, total_value = amount.ToString(CultureInfo.InvariantCulture) } }
            }
        };
        var updated = await apiClient.PutAsync<BillEnvelope>(command, before.Bill!.Url, payload, cancellationToken);
        if (!updated.IsSuccess) return updated.Error!;
        var after = await GetBillAsync(command, before.Bill.Url, cancellationToken);
        if (after.Error is not null) return after.Error;
        var updatedItem = after.Bill!.BillItems?.SingleOrDefault(candidate => candidate.Url == itemUrl);
        return updatedItem?.TotalValue == amount
            ? CommandResult.Success(command, "Bill item amount changed and verified.",
                new { before = SummarizeBill(before.Bill), after = SummarizeBill(after.Bill) })
            : CommandResult.Failure(command, Outcome.VerificationFailed,
                "Bill item amount did not match after update.", new { after = SummarizeBill(after.Bill) });
    }

    public async Task<CommandResult> AttachBillFileAsync(
        string bill,
        string file,
        string? description,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "bills attach";
        if (!File.Exists(file))
        {
            return CommandResult.Failure(command, Outcome.ValidationFailed, "The attachment file does not exist.");
        }
        var info = new FileInfo(file);
        if (info.Length > 5 * 1024 * 1024)
        {
            return CommandResult.Failure(command, Outcome.ValidationFailed, "Attachment exceeds FreeAgent's 5 MB limit.");
        }
        var contentType = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".pdf" => "application/x-pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            _ => null
        };
        if (contentType is null)
        {
            return CommandResult.Failure(command, Outcome.ValidationFailed, "Unsupported attachment type.");
        }
        var before = await GetBillAsync(command, bill, cancellationToken);
        if (before.Error is not null) return before.Error;
        var pocGuard = MutationGuard.RequirePocBill(command, before.Bill!);
        if (pocGuard is not null) return pocGuard;
        var proposal = new { before.Bill!.Url, before.Bill.Reference, fileName = info.Name, info.Length, contentType, description };
        var confirmGuard = MutationGuard.RequireConfirmation(command, confirmed, proposal);
        if (confirmGuard is not null) return confirmGuard;
        var data = Convert.ToBase64String(await File.ReadAllBytesAsync(file, cancellationToken));
        var payload = new { bill = new { attachment = new { data, file_name = info.Name, description, content_type = contentType } } };
        var updated = await apiClient.PutAsync<BillEnvelope>(command, before.Bill.Url, payload, cancellationToken);
        if (!updated.IsSuccess) return updated.Error!;
        var after = await GetBillAsync(command, before.Bill.Url, cancellationToken);
        if (after.Error is not null) return after.Error;
        return after.Bill!.Attachment?.FileName == info.Name
            ? CommandResult.Success(command, "Bill attachment uploaded and verified.", after.Bill.Attachment)
            : CommandResult.Failure(command, Outcome.VerificationFailed, "Attachment metadata was not present after upload.");
    }

    public async Task<CommandResult> RemoveBillAttachmentAsync(
        string bill,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "bills remove-attachment";
        var before = await GetBillAsync(command, bill, cancellationToken);
        if (before.Error is not null) return before.Error;
        var pocGuard = MutationGuard.RequirePocBill(command, before.Bill!);
        if (pocGuard is not null) return pocGuard;
        if (before.Bill!.Attachment is null)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed,
                "The selected POC bill has no attachment to remove.");
        }
        var proposal = new
        {
            bill = before.Bill.Url,
            before.Bill.Reference,
            attachment = before.Bill.Attachment
        };
        var confirmGuard = MutationGuard.RequireConfirmation(command, confirmed, proposal);
        if (confirmGuard is not null) return confirmGuard;
        var deleted = await apiClient.DeleteAsync(command, before.Bill.Attachment.Url, cancellationToken);
        if (!deleted.IsSuccess) return deleted.Error!;
        var after = await GetBillAsync(command, before.Bill.Url, cancellationToken);
        if (after.Error is not null) return after.Error;
        return after.Bill!.Attachment is null
            ? CommandResult.Success(command, "Bill attachment deleted and absence verified.", proposal)
            : CommandResult.Failure(command, Outcome.VerificationFailed,
                "FreeAgent accepted attachment deletion, but the bill still exposes attachment metadata.", after.Bill.Attachment);
    }

    public async Task<CommandResult> InspectSuggestionAsync(string bill, CancellationToken cancellationToken = default)
    {
        const string command = "payments inspect-suggestion";
        var selected = await GetBillAsync(command, bill, cancellationToken);
        if (selected.Error is not null) return selected.Error;
        var accounts = await apiClient.GetAsync<BankAccountsEnvelope>(command, "bank_accounts", cancellationToken);
        if (!accounts.IsSuccess) return accounts.Error!;
        var matches = new List<BankTransactionExplanationWire>();
        foreach (var account in accounts.Value!.BankAccounts)
        {
            var resource = $"bank_transaction_explanations?bank_account={Uri.EscapeDataString(account.Url)}";
            var explanations = await apiClient.GetAsync<ExplanationsEnvelope>(command, resource, cancellationToken);
            if (!explanations.IsSuccess) return explanations.Error!;
            matches.AddRange(explanations.Value!.Explanations.Where(explanation =>
                explanation.PaidBill == selected.Bill!.Url && explanation.MarkedForReview));
        }
        return matches.Count switch
        {
            0 => CommandResult.Failure(command, Outcome.BlockedBySandboxFixtureCapability,
                "No genuine unapproved guessed payment exists for this bill."),
            1 => CommandResult.Success(command, "Found one genuine unapproved guessed payment.", matches[0]),
            _ => CommandResult.Failure(command, Outcome.AmbiguousMatch,
                "More than one unapproved guessed payment matches this bill.", matches)
        };
    }

    public async Task<CommandResult> ChangeAmountWithSuggestionAsync(
        string bill,
        string item,
        decimal amount,
        bool allowDeleteSuggestion,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        const string command = "payments change-bill-amount-with-suggestion";
        if (!confirmed)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed,
                "No mutation performed. Repeat with --confirm after reviewing the selected bill, item, amount, and fallback flag.",
                new { bill, item, amount, allowDeleteSuggestion });
        }

        var before = await GetBillAsync(command, bill, cancellationToken);
        if (before.Error is not null) return before.Error;
        var pocGuard = MutationGuard.RequirePocBill(command, before.Bill!);
        if (pocGuard is not null) return pocGuard;
        var itemUrl = NormalizeResource("bill_items", item);
        var ownership = BillAnalysis.ValidateItemOwnership(command, before.Bill!, itemUrl);
        if (ownership.Outcome != Outcome.Succeeded) return ownership;
        var suggestions = await FindSuggestionsAsync(command, before.Bill!.Url, cancellationToken);
        if (suggestions.Error is not null) return suggestions.Error;
        if (suggestions.Items.Count == 0)
        {
            return CommandResult.Failure(command, Outcome.BlockedBySandboxFixtureCapability,
                "No genuine unapproved guessed payment exists for this bill.");
        }
        if (suggestions.Items.Count > 1)
        {
            return CommandResult.Failure(command, Outcome.AmbiguousMatch,
                "More than one unapproved guessed payment matches the bill.");
        }

        var firstAttempt = await SetBillAmountAsync(before.Bill.Url, itemUrl, amount, confirmed: true, cancellationToken);
        if (firstAttempt.Outcome == Outcome.Succeeded || !allowDeleteSuggestion)
        {
            return firstAttempt with
            {
                Command = command,
                Details = new { fallbackAllowed = allowDeleteSuggestion, firstAttempt = firstAttempt.Details }
            };
        }

        var suggestion = suggestions.Items[0];
        if (!suggestion.MarkedForReview || !suggestion.IsDeletable || suggestion.IsLocked)
        {
            return CommandResult.Failure(command, Outcome.PreconditionFailed,
                "The matching explanation is not an unlocked, deletable, unapproved guess; fallback deletion was refused.", suggestion);
        }

        var deleted = await apiClient.DeleteAsync(command, suggestion.Url, cancellationToken);
        if (!deleted.IsSuccess) return deleted.Error!;
        var retry = await SetBillAmountAsync(before.Bill.Url, itemUrl, amount, confirmed: true, cancellationToken);
        return retry with
        {
            Command = command,
            Summary = retry.Outcome == Outcome.Succeeded
                ? "Deleted the guarded unapproved guess and changed the bill amount. The transaction was not re-explained."
                : "The guarded guess was deleted, but the subsequent bill update failed.",
            Details = new { deletedSuggestion = suggestion.Url, firstAttempt = firstAttempt.Outcome, retry = retry.Details }
        };
    }

    private async Task<(List<BankTransactionExplanationWire> Items, CommandResult? Error)> FindSuggestionsAsync(
        string command,
        string billUrl,
        CancellationToken cancellationToken)
    {
        var accounts = await apiClient.GetAsync<BankAccountsEnvelope>(command, "bank_accounts", cancellationToken);
        if (!accounts.IsSuccess) return ([], accounts.Error);
        var matches = new List<BankTransactionExplanationWire>();
        foreach (var account in accounts.Value!.BankAccounts)
        {
            var resource = $"bank_transaction_explanations?bank_account={Uri.EscapeDataString(account.Url)}";
            var explanations = await apiClient.GetAsync<ExplanationsEnvelope>(command, resource, cancellationToken);
            if (!explanations.IsSuccess) return ([], explanations.Error);
            matches.AddRange(explanations.Value!.Explanations.Where(explanation =>
                explanation.PaidBill == billUrl && explanation.MarkedForReview));
        }
        return (matches, null);
    }

    public static string NormalizeResource(string collection, string value)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var absolute)) return absolute.AbsoluteUri;
        return $"https://api.sandbox.freeagent.com/v2/{collection}/{Uri.EscapeDataString(value)}";
    }

    private async Task<(List<TItem> Items, CommandResult? Error)> GetAllPagesAsync<TEnvelope, TItem>(
        string command,
        string resource,
        Dictionary<string, string?> query,
        Func<TEnvelope, List<TItem>> select,
        CancellationToken cancellationToken)
    {
        const int pageSize = 25;
        var all = new List<TItem>();
        for (var page = 1; ; page++)
        {
            query["page"] = page.ToString(CultureInfo.InvariantCulture);
            query["per_page"] = pageSize.ToString(CultureInfo.InvariantCulture);
            var encoded = string.Join('&', query.Where(pair => !string.IsNullOrWhiteSpace(pair.Value))
                .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}"));
            var response = await apiClient.GetAsync<TEnvelope>(command, $"{resource}?{encoded}", cancellationToken);
            if (!response.IsSuccess) return (all, response.Error);
            var items = select(response.Value!);
            all.AddRange(items);
            if (items.Count < pageSize) return (all, null);
        }
    }

    private static object SummarizeBill(BillWire bill) => new
    {
        bill.Url,
        bill.Reference,
        datedOn = bill.DatedOn,
        dueOn = bill.DueOn,
        bill.Currency,
        bill.TotalValue,
        bill.PaidValue,
        bill.DueValue,
        bill.NetValue,
        bill.SalesTaxValue,
        bill.Status,
        bill.PaidOn,
        fullyPaid = BillAnalysis.IsFullyPaid(bill),
        contact = bill.Contact,
        items = bill.BillItems,
        attachment = bill.Attachment
    };
}
