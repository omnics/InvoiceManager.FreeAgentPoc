using System.Text.Json.Serialization;

namespace FreeAgentSandboxPoc.FreeAgent;

public sealed record TokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("token_type")] string? TokenType,
    [property: JsonPropertyName("expires_in")] int? ExpiresIn);

public sealed record CompanyEnvelope([property: JsonPropertyName("company")] CompanyWire Company);
public sealed record UserEnvelope([property: JsonPropertyName("user")] UserWire User);
public sealed record UsersEnvelope([property: JsonPropertyName("users")] List<UserWire> Users);
public sealed record ContactsEnvelope([property: JsonPropertyName("contacts")] List<ContactWire> Contacts);
public sealed record ContactEnvelope([property: JsonPropertyName("contact")] ContactWire Contact);
public sealed record CategoriesEnvelope(
    [property: JsonPropertyName("admin_expenses_categories")] List<CategoryWire>? AdminExpensesCategories,
    [property: JsonPropertyName("cost_of_sales_categories")] List<CategoryWire>? CostOfSalesCategories,
    [property: JsonPropertyName("income_categories")] List<CategoryWire>? IncomeCategories,
    [property: JsonPropertyName("general_categories")] List<CategoryWire>? GeneralCategories)
{
    [JsonIgnore]
    public List<CategoryWire> Categories =>
        (AdminExpensesCategories ?? [])
        .Concat(CostOfSalesCategories ?? [])
        .Concat(IncomeCategories ?? [])
        .Concat(GeneralCategories ?? [])
        .ToList();
}
public sealed record BankAccountsEnvelope([property: JsonPropertyName("bank_accounts")] List<BankAccountWire> BankAccounts);
public sealed record BillsEnvelope([property: JsonPropertyName("bills")] List<BillWire> Bills);
public sealed record BillEnvelope([property: JsonPropertyName("bill")] BillWire Bill);
public sealed record ExplanationsEnvelope(
    [property: JsonPropertyName("bank_transaction_explanations")] List<BankTransactionExplanationWire> Explanations);
public sealed record ExplanationEnvelope(
    [property: JsonPropertyName("bank_transaction_explanation")] BankTransactionExplanationWire Explanation);
public sealed record BankTransactionsEnvelope(
    [property: JsonPropertyName("bank_transactions")] List<BankTransactionWire> BankTransactions);
public sealed record AccountLocksEnvelope(
    [property: JsonPropertyName("account_locks")] List<AccountLockWire> AccountLocks,
    [property: JsonPropertyName("earliest_lock_date")] DateOnly? EarliestLockDate,
    [property: JsonPropertyName("latest_lock_date")] DateOnly? LatestLockDate);

public sealed record CompanyWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("subdomain")] string? Subdomain,
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("currency")] string? Currency);

public sealed record UserWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("first_name")] string? FirstName,
    [property: JsonPropertyName("last_name")] string? LastName,
    [property: JsonPropertyName("role")] string? Role,
    [property: JsonPropertyName("permission_level")] int PermissionLevel);

public sealed record ContactWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("organisation_name")] string? OrganisationName,
    [property: JsonPropertyName("first_name")] string? FirstName,
    [property: JsonPropertyName("last_name")] string? LastName,
    [property: JsonPropertyName("status")] string? Status)
{
    public string DisplayName => ContactNaming.DisplayName(this);
}

public sealed record CategoryWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("group_description")] string? GroupDescription,
    [property: JsonPropertyName("nominal_code")] string? NominalCode,
    [property: JsonPropertyName("allowable_for_tax")] bool? AllowableForTax);

public sealed record BankAccountWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("bank_name")] string? BankName,
    [property: JsonPropertyName("currency")] string? Currency,
    [property: JsonPropertyName("current_balance")] decimal? CurrentBalance,
    [property: JsonPropertyName("is_personal")] bool? IsPersonal);

public sealed record AttachmentWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("content_type")] string? ContentType,
    [property: JsonPropertyName("file_name")] string? FileName,
    [property: JsonPropertyName("file_size")] long? FileSize,
    [property: JsonPropertyName("description")] string? Description);

public sealed record BillItemWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("bill")] string? Bill,
    [property: JsonPropertyName("category")] string? Category,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("quantity")] decimal? Quantity,
    [property: JsonPropertyName("unit")] string? Unit,
    [property: JsonPropertyName("total_value")] decimal TotalValue,
    [property: JsonPropertyName("total_value_ex_tax")] decimal? TotalValueExTax,
    [property: JsonPropertyName("sales_tax_rate")] decimal? SalesTaxRate,
    [property: JsonPropertyName("sales_tax_value")] decimal? SalesTaxValue,
    [property: JsonPropertyName("sales_tax_status")] string? SalesTaxStatus);

public sealed record BillWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("contact")] string Contact,
    [property: JsonPropertyName("reference")] string Reference,
    [property: JsonPropertyName("dated_on")] DateOnly DatedOn,
    [property: JsonPropertyName("due_on")] DateOnly DueOn,
    [property: JsonPropertyName("paid_on")] DateOnly? PaidOn,
    [property: JsonPropertyName("currency")] string? Currency,
    [property: JsonPropertyName("total_value")] decimal TotalValue,
    [property: JsonPropertyName("paid_value")] decimal PaidValue,
    [property: JsonPropertyName("due_value")] decimal DueValue,
    [property: JsonPropertyName("net_value")] decimal? NetValue,
    [property: JsonPropertyName("sales_tax_value")] decimal? SalesTaxValue,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("attachment")] AttachmentWire? Attachment,
    [property: JsonPropertyName("bill_items")] List<BillItemWire>? BillItems);

public sealed record BankTransactionExplanationWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("bank_transaction")] string BankTransaction,
    [property: JsonPropertyName("bank_account")] string BankAccount,
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("dated_on")] DateOnly DatedOn,
    [property: JsonPropertyName("gross_value")] decimal GrossValue,
    [property: JsonPropertyName("paid_bill")] string? PaidBill,
    [property: JsonPropertyName("marked_for_review")] bool MarkedForReview,
    [property: JsonPropertyName("is_locked")] bool IsLocked,
    [property: JsonPropertyName("locked_reason")] string? LockedReason,
    [property: JsonPropertyName("is_deletable")] bool IsDeletable);

public sealed record BankTransactionWire(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("amount")] decimal Amount,
    [property: JsonPropertyName("bank_account")] string BankAccount,
    [property: JsonPropertyName("dated_on")] DateOnly DatedOn,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("unexplained_amount")] decimal UnexplainedAmount,
    [property: JsonPropertyName("is_manual")] bool IsManual,
    [property: JsonPropertyName("transaction_id")] string? TransactionId,
    [property: JsonPropertyName("bank_transaction_explanations")] List<BankTransactionExplanationWire>? Explanations);

public sealed record AccountLockWire(
    [property: JsonPropertyName("locked_to_date")] DateOnly LockedToDate,
    [property: JsonPropertyName("user_lock")] bool UserLock,
    [property: JsonPropertyName("locked_by_description")] string? LockedByDescription);

public static class ContactNaming
{
    public static string DisplayName(ContactWire contact)
    {
        if (!string.IsNullOrWhiteSpace(contact.OrganisationName))
        {
            return contact.OrganisationName.Trim();
        }

        var person = string.Join(' ', new[] { contact.FirstName, contact.LastName }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim()));
        return person.Length > 0 ? person : "(unnamed contact)";
    }
}
