# FreeAgent Sandbox POC Plan

## Purpose

Build a disposable C#/.NET console application that proves how an unattended
application can authenticate to FreeAgent and perform the bill operations
needed by InvoiceManager. All live work targets FreeAgent's sandbox.

The POC must print sanitised request, response, and verification evidence for
every success and failure. It is investigative code, not production code.

## Repository Isolation

This is a standalone repository. It owns its solution, projects, tests,
documentation, fixtures, configuration, user-secrets identity, and ignored
artifacts. It must have no project references to InvoiceManager and must not be
added to the InvoiceManager solution or CI.

Any production integration is a later, separately reviewed implementation based
on the POC findings. Removing this repository and its dedicated user-secrets
entry must remove the POC completely.

## Clarifications

- FreeAgent bill items have no date. The requested date scenario changes the
  parent bill's `dated_on` value and verifies its items remain unchanged.
- "date range and/or contact and/or range" is interpreted as bill-date range,
  contact, and total-amount range. Reference substring is also supported.
- Date and contact filtering are server-side. Amount and reference filtering
  are local after retrieving all pages.
- A bill exposes `reference` and a contact URL, not an embedded supplier name.
  The POC resolves the contact and selects organisation name, then person name.
- An unapproved auto-guess is a bank transaction explanation with
  `marked_for_review=true`. This scenario requires level 6 Banking access;
  ordinary bill operations require level 5.

## Proposed Structure

```text
InvoiceManager.FreeAgentPoc/
  README.md
  PLAN.md
  MANUAL-SETUP.md
  FINDINGS.md
  FreeAgentSandboxPoc.slnx
  Directory.Build.props
  .gitignore
  src/FreeAgentSandboxPoc/
    FreeAgentSandboxPoc.csproj
    Program.cs
    Commands/
    FreeAgent/
    Output/
  tests/FreeAgentSandboxPoc.Tests/
  fixtures/
  artifacts/
```

Use `net11.0`, nullable reference types, `System.Text.Json`, injected
`HttpClient`, and xUnit. Keep FreeAgent wire DTOs separate from command results.
Use explicit result unions for expected API outcomes rather than exceptions for
normal authentication, validation, permission, not-found, conflict, and
remote-rejection paths.

## OAuth

Commands:

```text
auth login
auth status
auth forget
```

`auth login` generates and validates OAuth state, starts a temporary loopback
listener, opens the sandbox authorisation page, exchanges the returned code,
stores the refresh token, and verifies the personal profile and company.

The registered callback is:

```text
http://127.0.0.1:53682/callback/
```

The sandbox endpoints are:

```text
https://api.sandbox.freeagent.com/v2/approve_app
https://api.sandbox.freeagent.com/v2/token_endpoint
https://api.sandbox.freeagent.com/v2/
```

Use a unique POC `UserSecretsId`. Persist each rotated refresh token before
allowing further calls. Never print tokens, codes, client secrets,
`Authorization`, or attachment base64.

## Command Surface

```text
auth login|status|forget
contacts list
categories list
bank-accounts list

bills find [--from DATE] [--to DATE] [--contact URL_OR_ID]
           [--min-total DECIMAL] [--max-total DECIMAL]
           [--reference TEXT] [--view VIEW]
bills show --bill URL_OR_ID
bills create ...
bills attach --bill URL_OR_ID --file PATH [--description TEXT]
bills set-date --bill URL_OR_ID --date DATE
bills set-amount --bill URL_OR_ID --item URL_OR_ID --amount DECIMAL

payments inspect-suggestion --bill URL_OR_ID
payments change-bill-amount-with-suggestion
         --bill URL_OR_ID --item URL_OR_ID --amount DECIMAL
         [--allow-delete-suggestion]

scenarios seed
scenarios run-all --fixture-manifest PATH
scenarios cleanup --fixture-manifest PATH
```

Mutations print a before/after proposal and require `--confirm`. The scenario
runner may mutate without per-step confirmation only when the resource is in
its current-run manifest and has the unique POC run ID. It refuses all other
resources.

## Scenarios

### Find and read bills

Test date-only, contact-only, amount-only, combined criteria, no match,
ambiguous match, invalid ranges, invalid contact, and pagination. Never choose
silently among multiple matches.

For each bill show URL, reference, date, due date, currency, total, paid and due
values, status, `paid_on`, derived full-payment state, resolved contact display
name and URL, bill items, and attachment metadata. Return
`InconsistentRemoteState` when status and amounts disagree.

### Create a bill

Create a uniquely referenced single-item bill using a POC supplier and ordinary
spending category. Require `201`, follow `Location`, and verify all meaningful
fields with GET. Probe missing contact/reference, bad dates/category/decimal,
and more than 40 items separately.

### Attach an invoice

Attach a small non-sensitive PDF, then GET and verify its metadata. Explore an
open bill, paid bill, existing attachment, delete-and-reattach, over-5MB file,
unsupported MIME type, and invalid base64. Record whether a second attachment is
rejected or replaces the singular existing attachment.

### Change bill date

Change `dated_on` on an open POC bill. Verify date, due-date behavior, item URLs,
totals, and status. Probe an invalid date and, only with reversible level-8
setup, a locked period.

### Change bill amount

Require an explicit bill-item URL and update its `total_value`; never guess an
item on multi-item bills. Verify item total, recalculated bill total, tax, paid,
due, and status. Separately observe inclusive/exclusive VAT rounding. Probe an
item from another bill, zero/negative/over-precise amounts, paid or locked bill,
and missing item selection.

### Unapproved auto-suggested payment

Create or identify a genuine guessed Bill Payment explanation linked to the POC
bill, with `marked_for_review=true`. If the sandbox cannot construct one, report
`BlockedBySandboxFixtureCapability`; do not substitute an approved payment.

First attempt the amount update without changing the suggestion, capture the
response, and GET both resources afterward. Then, only with
`--allow-delete-suggestion --confirm`, require exactly one matching explanation
that is marked for review, deletable, and unlocked; delete it, verify the bank
transaction becomes unexplained, update the item, and verify both resources.
Do not automatically recreate or approve an explanation.

### Approved paid bill

Use a separate fixture. Prove its paid state, attachment behavior, direct amount
update behavior, and the explicit level-6 requirement for removing payment.
Never remove an approved payment outside its dedicated confirmed scenario.

## Failure Output

Every command prints a short human summary followed by JSON containing command,
outcome, stable exit code, local operation ID, sanitised request method/URI/body
summary, HTTP status/reason, safe response headers, parsed FreeAgent error or a
bounded raw body, and verification/before/after details.

Outcomes:

- `Succeeded`
- `ValidationFailed`
- `AuthenticationFailed`
- `PermissionDenied`
- `NotFound`
- `AmbiguousMatch`
- `PreconditionFailed`
- `RejectedByFreeAgent`
- `RateLimited`
- `TransportFailed`
- `DeserialisationFailed`
- `InconsistentRemoteState`
- `VerificationFailed`
- `BlockedBySandboxFixtureCapability`
- `NotRun`

Do not assume undocumented failure status codes; record the sandbox response.
Always use invariant decimal formatting and ISO `yyyy-MM-dd` dates.

## Tests

Unit-test OAuth URL/state handling, refresh rotation, redaction, error parsing,
pagination, filtering, contact-name selection, paid-state derivation, mutation
guards, item ownership, verification, exit codes, decimals, and dates using a
POC-local stub `HttpMessageHandler`. Unit tests require no credentials.

Live scenarios are excluded from ordinary tests and CI. `scenarios run-all`
emits a timestamped JSON report and fixture manifest beneath ignored
`artifacts/`. Cleanup is opt-in, manifest-bound, confirmed, dependency ordered,
and tolerant of already removed resources.

## Delivery

1. Follow `MANUAL-SETUP.md`; create the standalone solution and secure config.
2. Implement OAuth and read-only discovery.
3. Implement guarded bill creation, update, and attachment scenarios.
4. Explore approved-payment and genuine auto-guess behavior.
5. Write `FINDINGS.md` with observed statuses, errors, permissions, attachment
   semantics, payment behavior, VAT/rounding, and production recommendations.
6. Verify this repository builds/tests independently and has no InvoiceManager
   project, CI, configuration, or filesystem dependencies.

## Acceptance Criteria

The POC is complete when unattended refresh works; all requested searches and
fields are proven; create/date/amount/attachment mutations are verified; paid
and guessed-payment behaviors are separately evidenced; all failures are
classified and sanitised; no secret is exposed; mutations cannot escape POC
fixtures without explicit confirmation; and deleting this repository plus its
user-secrets entry removes the POC entirely.

## Official References

- https://dev.freeagent.com/docs/oauth
- https://dev.freeagent.com/docs/bills
- https://dev.freeagent.com/docs/contacts
- https://dev.freeagent.com/docs/attachments
- https://dev.freeagent.com/docs/bank_transactions
- https://dev.freeagent.com/docs/bank_transaction_explanations
- https://dev.freeagent.com/docs/account_locks
- https://dev.freeagent.com/docs/introduction
