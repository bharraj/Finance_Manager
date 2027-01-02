# Household privacy and development plan

Phase 2 includes [local sign-ins and household roles](household-access.md). The remaining privacy features below are design goals. The current CLI uses a single SQLite ledger with no user isolation. Use synthetic data for development. Do not combine private ledgers in the existing database.

## Who should see what

The main developer maintains the source, tests, documentation and household service. In the household, the developer signs in with the same role rules as everyone else. A Windows administrator can inspect the shared server and change its software. The personal protections below depend on keeping private data off that server. The other member uses the product on her Mac without developer tools or administrative responsibilities.

| Capability | Main developer | Other member |
| --- | --- | --- |
| Inspect code, calculations, migrations and synthetic test cases | Yes | No developer access required |
| Import, search, export and review personal records | Own records only | Own records only |
| View or edit a household item | As granted | As granted |
| Unlock another member's ledger or impersonate them | No | No |

## Start with a shared web app and separate private records

1. **Household web app.** Separate sign-ins work on the Windows host. Mac access still requires home network setup and testing. The shared service stores membership and deliberately shared information only. The saved ledger persists household contributions, expenses and budgets separately from the sample dashboard. All members can see the household’s saved history. Every household member should assume the server operator can read anything sent to that server. Keep private imports, private dashboards and recovery keys outside it.
2. **Personal space.** Each member keeps private statements, the ledger, reports and encrypted backups under their own control. For the first release, use a separate trusted personal tool and manually enter only the amount and purpose intended for sharing. There is no need to upload a personal statement to split a bill.
3. **Optional sharing.** Show a preview of the fields, recipients, period and permissions before publishing. Default to no sharing. For example, share a CAD 70 grocery contribution without sending the merchant, source account, salary, remaining balance or other purchases. A joint payment is recorded once. A reimbursement changes who paid, without increasing household spending.
4. **Dashboards.** Distinguish shared amounts from total family finances. Exclude private amounts from totals, filters, charts, counts, exports and AI summaries. Explain that another member may infer a contribution from a two-person total. Revocation stops future access through the app and cannot recall a copy already seen or exported.

## Developer workflow and trust boundary

- Document each feature's data flow, calculation, permissions and failure cases. Reproduce issues with fabricated households and a local test database. Provide a developer view of schema versions, service health and sanitized error codes. Exclude financial payloads from telemetry, support bundles, screenshots and build artifacts.
- A household password reset can restore household access only. Each owner controls private recovery. Explain how to restore an encrypted backup and the consequences of losing the recovery key. Keep personal storage outside the shared repository, server, synced folders and developer AI workspace.
- A browser page delivered by the developer's server can change on the next visit. It cannot establish privacy from that developer for personal files opened in the page. A locally installed app that the developer can silently replace has the same limitation.
- Before building an integrated personal app, establish an independent release process for code handling private data. Use an independently reviewed build and signing authority the developer cannot bypass, with no developer-controlled remote scripts or automatic updates outside that process. If that is impractical, keep the independent personal tool. The other member should never need to review source code to stay private.

## Delivery and acceptance checks

1. Build the shared dashboard against a synthetic household. Test simultaneous Windows and Mac sessions, invitations, read-only and edit privileges, denied direct requests, exports, and removal of access. Enforce permissions on the server for every request.
2. Test the sharing workflow with distinct dummy personal records. Inspect the actual network payload, server database, logs, backups and assistant output. Only the explicitly approved fields may appear. Verify joint payments and reimbursements do not inflate spending.
3. Evaluate an independently distributed personal app only after the shared workflow is useful. Test personal import and review offline, owner-only recovery, and rejection of unapproved releases. Keep private AI analysis off by default and separate from household chat.

Design references include [OWASP authorization guidance](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html) and [OWASP storage and key separation guidance](https://cheatsheetseries.owasp.org/cheatsheets/Cryptographic_Storage_Cheat_Sheet.html).
