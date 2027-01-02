# Finance Manager development roadmap

## Development checkpoint

- **Phase 3.1** · `codex/phase-3-1-household-storage` at `1eb8d11` passed 41 checks. Phase 2.5 is on main. Saved entries require an explicit amount.
- **Activation pending** · Starting Finance.Web with default settings migrates the existing development database. Keep using isolated tests until the user approves activation.
- **Next** · Preserve the saved ledger and selected month when returning from Settings or Members. Check `App.razor`, `Dashboard.razor`, `Settings.razor` and redirects in `Accounts.cs`. Add a regression in `HouseholdTour.cs`.
- **After that** · Distinguish unset budgets from zero, then support transaction corrections. Review before activating and merging.
- **Tests** · Run `dotnet build FinanceManager.sln`, then `dotnet run --project tests/<project>` for Finance.Checks, Finance.WebChecks and Finance.BrowserChecks. Browser checks use temporary data and require Chrome.
- **Privacy** · Use fictional shared data. Personal ledgers stay off the household server.

## Household goal

The first question for the household dashboard is "How much of what we put in this month is left?" Answering it requires only shared contributions and spending. Neither person's salary, bank statement or private account balance belongs in that calculation.

## Phase 1 · Try the shared workflow locally

The original demo used one browser session. Phase 2 keeps the three fictional months from September through November 2026. Alex and Sam are sample contributors. New activity uses the signed-in member's username.

From the repository root, start the demo with the .NET 10 SDK and ASP.NET Core 10 runtime installed.

```powershell
dotnet run --project src/Finance.Web
```

Open [the local sign-in page](https://localhost:7186/) on the same computer and create a test household. See [the certificate setup](../README.md) if necessary. Stop a foreground run with Ctrl+C. If the demo is already running, use the existing instance. To stop a background preview on Windows, locate the Finance.Web process for this checkout in Task Manager and end it before rebuilding.

### Walk through one transaction

1. **Overview.** In November, Alex and Sam contributed $4,500.00 and recorded $2,869.60 in shared expenses. That leaves $1,630.40 of the month's contributions. The app does not know the actual bank balance or carry money forward.
2. **Add entry.** Leave the example at $25 for groceries. Preview shows the date, amount, category, member and type. Back lets you revise the entry. Choose **Confirm entry**. The remaining amount falls to $1,605.40 and groceries rise to $530.80.
3. **Budgets.** Edit the November grocery limit to $500. The $30.80 warning means spending exceeded the plan. Editing a limit does not move any money. Switch to October and verify its $650 limit is unchanged.
4. **Activity.** Filter to contributions. These add money to the pool. Expenses take money out. The member on an expense means who recorded it, not who is owed a reimbursement.
5. **Reset.** As owner, choose **Reset sample activity** in the footer. This restores the original months for everyone in this household. Reload the other session to see the change.

### Follow the code

| File | What to inspect |
| --- | --- |
| [Program.cs](../src/Finance.Web/Program.cs) | Configures HTTPS, Identity, protected cookies and server-rendered Razor components. |
| [DemoData.cs](../src/Finance.Web/DemoData.cs) | Creates a new fictional household history for each household. |
| [EditorDialog.razor](../src/Finance.Web/EditorDialog.razor) | Collects entries and shows the preview using dialog.js. HouseholdActions.cs validates each submission on the server. |
| [HouseholdMonth.cs](../src/Finance.Household/HouseholdMonth.cs) | Validates entries, adds integer CAD cents, and calculates the remaining pool and category totals. A contribution has no spending category. |
| [Dashboard.razor](../src/Finance.Web/Dashboard.razor) | Displays those calculated values, supports month selection and filters activity. |
| [Checks](../tests/Finance.Checks/Program.cs) | Exercises the household calculations and the existing personal ledger separately. |

The dependency path is Finance.Web → Finance.Household. The existing Finance.Cli → Finance.Core path handles personal CSVs and SQLite separately. The web project has no connection to that database. Never enter private information in this shared interface.

```powershell
dotnet build FinanceManager.sln
dotnet run --project tests/Finance.Checks
dotnet run --project tests/Finance.WebChecks
```

## Phase 1.5 · Upgrade the runtime and prepare Windows hosting

The solution now has six .NET 10 projects including the Phase 2 web checks. The development profile uses HTTPS on port 7186. The published copy uses HTTPS on port 5286 in a terminal or as a Windows service. Both default to local access. Installing the service is a separate administrator action.

Follow the [Windows hosting walkthrough](windows-service.md) to verify SDK selection, build, run the checks and test the published app. After registration, verify the service identity, startup mode, listener and behavior after restarting it.

## Phase 2 · Establish who can do what

**Available locally.** Create a household, invite a viewer or editor, change permissions and revoke access. The web app saves accounts and permissions separately from sample expenses. The [Phase 2 walkthrough](household-access.md) shows how to try both sides and trace the server checks.

**Verify** with two browser sessions. The web checks also exercise a third nonmember, rejected requests, expired invitations and session revocation. Cross-device testing with Safari on the Mac still requires a separately configured home network service.

## Phase 2.5 · Prepare for shared use

Owners can promote another member to equal ownership. Everyone can manage their own password and recovery code. [Try the walkthrough](household-access.md) to test the access log, one-time invitation display, duplicate submission protection and password recovery. The first database upgrade checks and backs up the legacy account database before applying migrations.

## Phase 3 · Save shared records reliably

Start without an assumed split. Agree on which costs are shared and review a month of actual spending together before choosing a funding method. Record who paid separately from who entered a purchase. A shared budget should work without sharing personal income.

### Phase 3.1 · Separate saved and sample activity

The [saved ledger](household-access.md#phase-31--saved-ledger) starts empty, keeps shared entries and budget revisions across restarts, rejects stale budget edits and prevents duplicate retries. The personal CLI remains independent.

### Remaining Phase 3 work

Add account and category management, changes and corrections, shared goals, and backup and restore. Model reimbursements separately from purchases. Provide a preview of what is shared and with whom. The person administering the shared server can inspect data that reaches it. Only explicitly shared data belongs there.

**Verify** by restarting, restoring an isolated backup, retrying a submission, and recording concurrent changes from both devices. Confirm a joint bill and a reimbursement count as one expense. Inspect logs and backups for unexpected information.

## Phase 4 · Protect each person's private finances

Start with independent personal tools on each owner's device. The shared app should work without importing any private statements. Evaluate a separately distributed private client, owner-controlled recovery, statement mappings and reconciliation against fabricated examples. Follow the [household privacy plan](household-privacy.md) before handling private records. A client that the developer can silently replace cannot provide the requested separation.

**Verify** with distinct synthetic records on each device. Only approved fields may leave the private client. Inspect server traffic, exports and recovery flows. Demonstrate that household administration cannot unlock private data.

## Phase 5 · Optional coaching

Provide permission-checked aggregate reviews and measurable goals. Use shared figures for household reviews. Keep personal reviews separately under each owner's control. The app must still support all normal budgeting tasks with AI disabled.

**Verify** that summaries reconcile to visible records, explain incomplete months, respect revocation and omit private data. Review an example together and trace each claim to a visible calculation.

For each phase, document the user problem, trace one change through the code, demonstrate a successful action and a failure case, and state what remains unavailable.
