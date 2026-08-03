using FreeAgentSandboxPoc.Commands;
using FreeAgentSandboxPoc.FreeAgent;
using FreeAgentSandboxPoc.Output;

var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

var parsed = CommandLine.Parse(args);
var writer = new ConsoleResultWriter();
var command = string.Join(' ', parsed.Positionals.Take(2));

CommandResult result;
try
{
    var secrets = new UserSecretsStore();
    var values = await secrets.ReadAsync(cancellation.Token);
    var options = FreeAgentOptions.From(values);
    using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    var tokens = new TokenProvider(httpClient, secrets, options);
    var api = new FreeAgentApiClient(httpClient, tokens, options);
    var oauth = new OAuthService(options, tokens, secrets, api);
    var service = new FreeAgentService(api);
    var scenarios = new ScenarioService(api, service);

    result = command.ToLowerInvariant() switch
    {
        "config check" => CommandResult.Success("config check", "Configuration presence checked; values were not printed.", new
        {
            clientIdPresent = !string.IsNullOrWhiteSpace(options.ClientId),
            clientSecretPresent = !string.IsNullOrWhiteSpace(options.ClientSecret),
            refreshTokenPresent = !string.IsNullOrWhiteSpace(options.RefreshToken),
            apiHost = options.ApiBase.Host,
            callback = options.RedirectUri.AbsoluteUri
        }),
        "auth login" => await oauth.LoginAsync(cancellation.Token),
        "auth status" => await oauth.StatusAsync(cancellation.Token),
        "auth forget" => await oauth.ForgetAsync(cancellation.Token),
        "contacts list" => await service.ListContactsAsync(cancellation.Token),
        "categories list" => await service.ListCategoriesAsync(cancellation.Token),
        "bank-accounts list" => await service.ListBankAccountsAsync(cancellation.Token),
        "bills find" => await FindBills(service, parsed, cancellation.Token),
        "bills show" => Required(parsed, "bill", out var showBill)
            ?? await service.ShowBillAsync(showBill!, cancellation.Token),
        "bills create" => await CreateBill(service, parsed, cancellation.Token),
        "bills attach" => await AttachBill(service, parsed, cancellation.Token),
        "bills remove-attachment" => Required(parsed, "bill", out var attachmentBill)
            ?? await service.RemoveBillAttachmentAsync(attachmentBill!, parsed.Has("confirm"), cancellation.Token),
        "bills set-date" => await SetDate(service, parsed, cancellation.Token),
        "bills set-amount" => await SetAmount(service, parsed, cancellation.Token),
        "payments inspect-suggestion" => Required(parsed, "bill", out var inspectBill)
            ?? await service.InspectSuggestionAsync(inspectBill!, cancellation.Token),
        "payments change-bill-amount-with-suggestion" => await ChangeWithSuggestion(service, parsed, cancellation.Token),
        "scenarios seed" => await scenarios.SeedAsync(parsed.Has("confirm"), cancellation.Token),
        "scenarios run-all" => Required(parsed, "fixture-manifest", out var runManifest)
            ?? await scenarios.RunAllAsync(runManifest!, cancellation.Token),
        "scenarios prepare-approved-payment" => Required(parsed, "fixture-manifest", out var paymentManifest)
            ?? await scenarios.PrepareApprovedPaymentAsync(paymentManifest!, parsed.Has("confirm"), cancellation.Token),
        "scenarios import-guess-candidate" => Required(parsed, "fixture-manifest", out var guessManifest)
            ?? await scenarios.ImportGuessCandidateAsync(guessManifest!, parsed.Has("confirm"), cancellation.Token),
        "scenarios probe-account-lock" => Required(parsed, "fixture-manifest", out var lockManifest)
            ?? await scenarios.ProbeAccountLockAsync(lockManifest!, parsed.Has("confirm"), cancellation.Token),
        "scenarios cleanup" => Required(parsed, "fixture-manifest", out var cleanupManifest)
            ?? await scenarios.CleanupAsync(cleanupManifest!, parsed.Has("confirm"), cancellation.Token),
        _ => Usage()
    };
}
catch (OperationCanceledException)
{
    result = CommandResult.Failure(command, Outcome.TransportFailed, "Operation cancelled.");
}
catch (InvalidOperationException exception)
{
    result = CommandResult.Failure(command, Outcome.PreconditionFailed, exception.Message);
}

writer.Write(result);
return result.ExitCode;

static async Task<CommandResult> FindBills(FreeAgentService service, CommandLine line, CancellationToken cancellationToken)
{
    DateOnly? from = null;
    DateOnly? to = null;
    decimal? minimum = null;
    decimal? maximum = null;
    if (line.Has("from"))
    {
        if (!line.TryDate("from", out var parsed)) return Invalid("--from must use yyyy-MM-dd.");
        from = parsed;
    }
    if (line.Has("to"))
    {
        if (!line.TryDate("to", out var parsed)) return Invalid("--to must use yyyy-MM-dd.");
        to = parsed;
    }
    if (line.Has("min-total"))
    {
        if (!line.TryDecimal("min-total", out var parsed)) return Invalid("--min-total must be an invariant decimal.");
        minimum = parsed;
    }
    if (line.Has("max-total"))
    {
        if (!line.TryDecimal("max-total", out var parsed)) return Invalid("--max-total must be an invariant decimal.");
        maximum = parsed;
    }
    return await service.FindBillsAsync(from, to, line.Get("contact"), minimum, maximum,
        line.Get("reference"), line.Get("view"), cancellationToken);
}

static async Task<CommandResult> CreateBill(FreeAgentService service, CommandLine line, CancellationToken cancellationToken)
{
    var contact = line.Get("contact");
    var category = line.Get("category");
    var reference = line.Get("reference");
    var description = line.Get("description");
    var missing = string.IsNullOrWhiteSpace(contact) ? Invalid("--contact is required.")
        : string.IsNullOrWhiteSpace(category) ? Invalid("--category is required.")
        : string.IsNullOrWhiteSpace(reference) ? Invalid("--reference is required.")
        : string.IsNullOrWhiteSpace(description) ? Invalid("--description is required.")
        : null;
    if (missing is not null) return missing;
    if (!line.TryDate("date", out var date)) return Invalid("--date is required and must use yyyy-MM-dd.");
    if (!line.TryDate("due", out var due)) return Invalid("--due is required and must use yyyy-MM-dd.");
    if (!line.TryDecimal("amount", out var amount)) return Invalid("--amount is required and must be an invariant decimal.");
    decimal? taxRate = null;
    if (line.Has("tax-rate"))
    {
        if (!line.TryDecimal("tax-rate", out var parsed)) return Invalid("--tax-rate must be an invariant decimal.");
        taxRate = parsed;
    }
    return await service.CreateBillAsync(contact!, category!, reference!, date, due, amount, description!, taxRate,
        line.Has("confirm"), cancellationToken);
}

static async Task<CommandResult> AttachBill(FreeAgentService service, CommandLine line, CancellationToken cancellationToken)
{
    var bill = line.Get("bill");
    var file = line.Get("file");
    var missing = string.IsNullOrWhiteSpace(bill) ? Invalid("--bill is required.")
        : string.IsNullOrWhiteSpace(file) ? Invalid("--file is required.")
        : null;
    return missing ?? await service.AttachBillFileAsync(bill!, file!, line.Get("description"), line.Has("confirm"), cancellationToken);
}

static async Task<CommandResult> SetDate(FreeAgentService service, CommandLine line, CancellationToken cancellationToken)
{
    var missing = Required(line, "bill", out var bill);
    if (missing is not null) return missing;
    if (!line.TryDate("date", out var date)) return Invalid("--date is required and must use yyyy-MM-dd.");
    return await service.SetBillDateAsync(bill!, date, line.Has("confirm"), cancellationToken);
}

static async Task<CommandResult> SetAmount(FreeAgentService service, CommandLine line, CancellationToken cancellationToken)
{
    var bill = line.Get("bill");
    var item = line.Get("item");
    var missing = string.IsNullOrWhiteSpace(bill) ? Invalid("--bill is required.")
        : string.IsNullOrWhiteSpace(item) ? Invalid("--item is required.")
        : null;
    if (missing is not null) return missing;
    if (!line.TryDecimal("amount", out var amount)) return Invalid("--amount is required and must be an invariant decimal.");
    return await service.SetBillAmountAsync(bill!, item!, amount, line.Has("confirm"), cancellationToken);
}

static async Task<CommandResult> ChangeWithSuggestion(
    FreeAgentService service,
    CommandLine line,
    CancellationToken cancellationToken)
{
    var bill = line.Get("bill");
    var item = line.Get("item");
    if (string.IsNullOrWhiteSpace(bill)) return Invalid("--bill is required.");
    if (string.IsNullOrWhiteSpace(item)) return Invalid("--item is required.");
    if (!line.TryDecimal("amount", out var amount)) return Invalid("--amount is required and must be an invariant decimal.");
    return await service.ChangeAmountWithSuggestionAsync(bill, item, amount,
        line.Has("allow-delete-suggestion"), line.Has("confirm"), cancellationToken);
}

static CommandResult? Required(CommandLine line, string name, out string? value)
{
    value = line.Get(name);
    return string.IsNullOrWhiteSpace(value) ? Invalid($"--{name} is required.") : null;
}

static CommandResult Invalid(string message) =>
    CommandResult.Failure("arguments", Outcome.ValidationFailed, message);

static CommandResult Usage() => CommandResult.Failure("help", Outcome.ValidationFailed,
    "Unknown command. See README.md for the supported command surface.");
