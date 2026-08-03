# FreeAgent Sandbox POC Findings

## Status

Implementation, credential-free tests, and the first live sandbox run are
complete. Evidence was collected on 3 August 2026 against `Omnics Sandbox` with
permission level 8. The run used one synthetic contact, two uniquely prefixed
bills, one approved payment, one imported transaction, and a genuine Guess.
All resources are recorded in the ignored fixture manifest for guarded cleanup.

## Implemented probes

| Area | Probe | Live observation |
|---|---|---|
| OAuth | Authorization-code state validation and rotating refresh-token reuse | Succeeded across new processes; company `Omnics Sandbox`, role Director, permission 8 |
| Permissions | Authenticated user role and permission level | Level 8 confirmed through API |
| Discovery | Contacts, categories, bank accounts, paginated bill search | 1 synthetic bank, 138 categories, initially 0 contacts; combined date/amount/reference filtering succeeded |
| Bills | Create, read, date update, explicit item-amount update | Two bills created; date and amount changes verified with stable item URLs |
| Attachments | Upload, replace, delete, and re-attach | All succeeded; second upload replaced the original attachment with a new URL |
| Payment state | Status/amount/paid-date consistency | Approved explanation produced Paid, due 0, and `paid_on`; amount update returned 422 locked errors |
| Guess | Locate exactly one unapproved guessed Bill Payment | Imported matching history produced `marked_for_review=true`, deletable, unlocked Guess |
| Guess fallback | Guarded delete then bill-item update | Update first returned 422; exact Guess deletion unlocked the update immediately |
| Account lock | Reversible user-lock probe | Blocked before mutation because the fresh sandbox supplied no permitted lock-date range |
| Cleanup | Run-manifest-bound, dependency-ordered deletion | Succeeded; repeat cleanup was idempotent and post-check found 0 POC contacts/bills |

## Observed behaviour

- Changing `dated_on` from `2026-08-02` to `2026-08-03` did not alter `due_on`,
  bill-item URL, total, VAT, or status.
- Changing a VAT-inclusive item from GBP 121.00 to GBP 125.50 recalculated net
  from GBP 100.83 to GBP 104.58 and VAT from GBP 20.17 to GBP 20.92. Changing
  it later to GBP 130.00 produced net GBP 108.33 and VAT GBP 21.67.
- Selecting an item URL belonging to the other POC bill was rejected locally
  before a mutation request.
- A second attachment upload replaced the first: attachment URL `176456` became
  `176457`. Explicit deletion was observable immediately and re-attachment
  created URL `176459`.
- PDF attachment upload succeeded on an approved paid bill.
- An approved Bill Payment set status to `Paid`, paid/due values to 122/0, and
  `paid_on` to `2026-08-03`.
- Amount changes on both the approved paid bill and the bill with an unapproved
  Guess returned HTTP 422 with `cached_total_value is locked and cannot be
  changed` and `bill_items.total_value is locked and cannot be changed`.
- A matching imported statement transaction generated a genuine `Bill Payment`
  explanation with `marked_for_review=true`, `is_deletable=true`,
  `is_locked=false`, and the expected `paid_bill` URL.
- After the exact unapproved Guess was deleted, the same amount update succeeded
  and the imported transaction was deliberately left unexplained.
- Confirmation guards returned `PreconditionFailed` without mutation for bill
  dates, attachments, approved-payment setup, Guess imports, and payment fallback.
- The account-lock endpoint omitted both permitted-date attributes. Per the API
  contract, no user lock could be created, so the probe stopped without changing
  account state.
- Cleanup deleted explanations before transactions, bills, and contact. Removing
  the approved API-created explanation also removed its matching bank transaction;
  the separately imported Guess transaction remained and was deleted explicitly.
- A second cleanup run classified all seven resources as already absent. The
  synthetic bank account remained present with GBP 0 balance.

## Production recommendations

- Preserve sandbox/production host separation, rotating-token persistence,
  redaction, explicit item ownership, and idempotent verification.
- Treat either approved or unapproved Bill Payment explanations as amount locks.
  Do not retry an amount update until the relationship is deliberately handled.
- Never delete an approved payment as an automatic recovery action.
- Permit unapproved-Guess deletion only with the same checks used by this POC:
  exactly one matching `paid_bill`, marked for review, deletable, and unlocked.
- Expect attachment upload to replace the singular existing attachment. Require
  an explicit replacement decision and retain metadata evidence.
- Keep VAT values from the server; do not reproduce FreeAgent rounding locally.
- Treat account-lock capability as company-state-dependent, even with level 8.
- Review the ignored JSON reports before translating these observations into a
  production InvoiceManager integration.
