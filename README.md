# InvoiceManager FreeAgent Sandbox POC

Standalone .NET 11 console proof of concept for exploring FreeAgent sandbox
OAuth, bill discovery, guarded bill mutations, attachments, and payment-state
behaviour. It has no project, configuration, CI, or filesystem dependency on
InvoiceManager.

- [POC plan](PLAN.md)
- [Manual setup](MANUAL-SETUP.md)
- [Live findings](FINDINGS.md)

## Safety model

- Every API URI is required to use `https://api.sandbox.freeagent.com/v2/`.
- Mutations require `--confirm` and bills must use an `IMFA-POC-` reference.
- Scenario cleanup is bound to a generated manifest and deletes bills before
  their contact.
- Tokens, OAuth codes, client secrets, authorization headers, and attachment
  base64 are never included in result output.
- A rotated refresh token is persisted before its access token can be used.
- Live scenarios are never run by ordinary unit tests or CI.

## Build and test

The POC targets `net11.0`; the .NET 11 SDK is required.

```powershell
dotnet build .\FreeAgentSandboxPoc.slnx
dotnet test .\tests\FreeAgentSandboxPoc.Tests\FreeAgentSandboxPoc.Tests.csproj
```

## Add OAuth credentials safely

Run this from the repository root. The secret is entered interactively and is
not placed in source, an environment variable, or literal shell history.

```powershell
$pocClientId = Read-Host "FreeAgent OAuth identifier"
$pocClientSecret = Read-Host "FreeAgent OAuth secret" -MaskInput
@{
  "FreeAgent:ClientId" = $pocClientId
  "FreeAgent:ClientSecret" = $pocClientSecret
} | ConvertTo-Json | dotnet user-secrets set --project .\src\FreeAgentSandboxPoc
Remove-Variable pocClientId, pocClientSecret
```

Check presence without displaying either value:

```powershell
dotnet run --project .\src\FreeAgentSandboxPoc -- config check
```

## Authorize the sandbox

Sign out of production FreeAgent or use a sandbox-only private browser first.

```powershell
dotnet run --project .\src\FreeAgentSandboxPoc -- auth login
dotnet run --project .\src\FreeAgentSandboxPoc -- auth status
```

The first command listens only on the registered loopback callback, verifies
OAuth state, stores the refresh token in the project's user-secrets entry, and
prints the sandbox company and permission level without printing tokens.

## Read-only discovery

```powershell
dotnet run --project .\src\FreeAgentSandboxPoc -- contacts list
dotnet run --project .\src\FreeAgentSandboxPoc -- categories list
dotnet run --project .\src\FreeAgentSandboxPoc -- bank-accounts list
dotnet run --project .\src\FreeAgentSandboxPoc -- bills find --from 2026-01-01 --to 2026-12-31
dotnet run --project .\src\FreeAgentSandboxPoc -- bills show --bill BILL_ID
```

`bills find` also accepts `--contact`, `--min-total`, `--max-total`,
`--reference`, and `--view`. Dates use `yyyy-MM-dd`; decimals use a dot.

## Guarded bill commands

Each mutation first returns a proposal unless `--confirm` is supplied.

```text
bills create --contact ID --category ID --reference IMFA-POC-... \
  --date YYYY-MM-DD --due YYYY-MM-DD --amount 120.00 \
  --description TEXT [--tax-rate 20] [--confirm]

bills attach --bill ID --file PATH [--description TEXT] [--confirm]
bills remove-attachment --bill ID [--confirm]
bills set-date --bill ID --date YYYY-MM-DD [--confirm]
bills set-amount --bill ID --item ID --amount 125.00 [--confirm]
payments inspect-suggestion --bill ID
payments change-bill-amount-with-suggestion --bill ID --item ID \
  --amount 125.00 [--allow-delete-suggestion] [--confirm]
```

The payment fallback will delete only one explanation that matches the bill and
is simultaneously marked for review, deletable, and unlocked. It never
recreates or approves an explanation.

## Manifest-bound scenarios

```powershell
dotnet run --project .\src\FreeAgentSandboxPoc -- scenarios seed
dotnet run --project .\src\FreeAgentSandboxPoc -- scenarios seed --confirm
dotnet run --project .\src\FreeAgentSandboxPoc -- scenarios run-all --fixture-manifest PATH
dotnet run --project .\src\FreeAgentSandboxPoc -- scenarios prepare-approved-payment --fixture-manifest PATH --confirm
dotnet run --project .\src\FreeAgentSandboxPoc -- scenarios import-guess-candidate --fixture-manifest PATH --confirm
dotnet run --project .\src\FreeAgentSandboxPoc -- scenarios probe-account-lock --fixture-manifest PATH --confirm
dotnet run --project .\src\FreeAgentSandboxPoc -- scenarios cleanup --fixture-manifest PATH
dotnet run --project .\src\FreeAgentSandboxPoc -- scenarios cleanup --fixture-manifest PATH --confirm
```

Seeding creates one uniquely named synthetic supplier and two open bills. The
safe runner reads and validates those fixtures and searches for a genuine
unapproved Guess explanation. Reports and manifests are written under ignored
`artifacts/`. Focused mutation commands are used to collect mutation findings.
The payment-history and Guess commands add every explanation and transaction to
the same manifest. Cleanup removes explanations, transactions, bills, then the
contact, and tolerates resources already removed by FreeAgent cascading rules.

## Remove local authorization

```powershell
dotnet run --project .\src\FreeAgentSandboxPoc -- auth forget
dotnet user-secrets clear --project .\src\FreeAgentSandboxPoc
```
