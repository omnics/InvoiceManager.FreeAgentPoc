# Manual Setup

Keep every step in FreeAgent's sandbox. Do not enter production company data,
connect a real bank account, or authorise against the real company.

## Fixed Values

| Setting | Value |
|---|---|
| App name | `InvoiceManager FreeAgent Sandbox POC` |
| Homepage, if required | `http://127.0.0.1:53682/` |
| Redirect URI | `http://127.0.0.1:53682/callback/` |
| API base | `https://api.sandbox.freeagent.com/v2/` |
| Authorisation | `https://api.sandbox.freeagent.com/v2/approve_app` |
| Token endpoint | `https://api.sandbox.freeagent.com/v2/token_endpoint` |
| Bank name | `InvoiceManager POC Synthetic Bank` |

The redirect URI must match exactly, including its trailing slash. If the
dashboard refuses HTTP loopback, retain the validation message and change both
registration and implementation together to an exact `https://localhost`
callback using the .NET development certificate.

## 1. Create the Sandbox Company

1. Open https://signup.sandbox.freeagent.com/.
2. Create a temporary account using an email you control and a distinct password
   stored in a password manager.
3. Verify the email if requested and sign in.
4. Complete every onboarding stage; incomplete setup causes unexpected API
   errors.
5. Use recognisably fictitious details such as `InvoiceManager POC Ltd`, UK
   limited company, GBP, and dates allowing current/prior-period bills.
6. Configure VAT registration with dummy sandbox details so VAT calculations
   and rounding can be explored.
7. Import no real contacts, bills, files, or statements and connect no bank feed.
8. Record the sandbox email, company name, and any expiry outside the repository.

## 2. Verify Permissions

1. Open **Settings** → **Users** and select the sandbox owner.
2. The account owner cannot change their own access level, so the current UI may
   not show a permission slider. Confirm level-8-only settings such as **Account
   Locking**, **VAT Registration**, **Reset Data**, and **Login Attempts** are
   visible. The implemented `auth status` command later verifies the API's
   numeric `permission_level` is 8. Bills need level 5, banking/payment
   explanations level 6, and account-lock experiments level 8.

## 3. Prepare a Synthetic Bank Account

1. Open **Banking** → **Bank Accounts**.
2. Edit a suitable onboarding account or add a new **Bank Account**.
3. Name it `InvoiceManager POC Synthetic Bank`.
4. Keep it a business account, set opening balance to zero, and enable
   **Guess explanations for my transactions**.
5. Do not connect a feed. If validation requires bank-like identifiers, use only
   fictitious sandbox values.
6. Save, reopen, and verify Guess remains enabled.

Guess must be enabled before the POC imports its synthetic transaction. Do not
approve any resulting orange **For approval** explanation.

## 4. Create the Developer App

1. Open https://dev.freeagent.com/, create/verify a developer account, sign in,
   and open **My Apps**.
2. Select **Create New App**.
3. Name it `InvoiceManager FreeAgent Sandbox POC`.
4. Describe it as a disposable local console POC for sandbox bill behavior.
5. If required, use homepage `http://127.0.0.1:53682/`.
6. Set the exact OAuth redirect URI to
   `http://127.0.0.1:53682/callback/` and remove unrelated defaults unless the
   dashboard requires them.
7. Save and record the **OAuth identifier** and **OAuth secret** directly in a
   dedicated password-manager entry.
8. Never paste credentials into source, committed files, issues, chat, email, or
   literal shell commands. Do not use Google OAuth Playground for this POC.

## 5. Configure and Authorise the Implemented POC

After the console project exists:

1. Follow its README to put the identifier and secret only in the POC project's
   unique user-secrets store.
2. Run the configuration check and ensure it reports presence without values.
3. Sign out of production FreeAgent or use a sandbox-only private browser.
4. Run `auth login`.
5. Verify the printed host is `api.sandbox.freeagent.com`.
6. Sign in with the sandbox identity; verify the app and fictitious company on
   the consent page, then select **Allow access**.
7. Verify the browser returns to `http://127.0.0.1:53682/callback/`.
8. Confirm the terminal reports the sandbox user/company without token values.
9. Run `auth status` from a new process to prove refresh-token reuse.

Stop and deny access if the consent page shows the real company or a production
API host.

## 6. Ready and Guess Checks

Before seeding, verify the fictitious company, level-8 user, synthetic bank,
enabled Guess, absence of real data, no unintended account lock, and successful
read-only contact/category/bank discovery.

When a synthetic transaction becomes **For approval**, do not approve, edit, or
delete it. Let the POC inspect it. Confirm the destructive fallback only when
the displayed bill reference and transaction belong to the current POC run. If
no genuine guess is produced, record the scenario as blocked rather than
substituting an approved payment.

## 7. Cleanup

1. Retain findings and the fixture manifest until review is complete.
2. Optionally run guarded scenario cleanup and inspect its deletion plan.
3. Revoke/delete the developer app and remove the dedicated local user-secrets.
4. Remove this repository.
5. Let the temporary sandbox expire or delete it if FreeAgent offers that option.
6. Never perform cleanup against production FreeAgent.

## Checklist

- [ ] Sandbox company created and onboarding completed.
- [ ] Owner confirmed at level 8.
- [ ] No real company or bank data entered.
- [ ] Synthetic business bank account created with Guess enabled.
- [ ] Developer app registered with exact loopback redirect.
- [ ] Credentials stored outside the repository.
- [ ] Credentials added only to the POC user-secrets store.
- [ ] OAuth approved against the sandbox company.
- [ ] `auth status` succeeds from a new process.

## References

- https://dev.freeagent.com/docs/quick_start
- https://dev.freeagent.com/docs/oauth
- https://dev.freeagent.com/docs/users
- https://support.freeagent.com/hc/en-us/articles/115001793224-How-to-enable-Guess
- https://support.freeagent.com/hc/en-us/articles/115001586004-How-does-Guess-explain-your-transactions
- https://dev.freeagent.com/docs/rotating_client_secrets
