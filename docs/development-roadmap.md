# Finance Manager development roadmap

The first question for the household dashboard is "How much of what we put in this month is left?" Answering it requires only shared contributions and spending. Neither person's salary, bank statement or private account balance belongs in that calculation.

## Phase 1 · Try the shared workflow locally

**Available now.** This is a disposable Blazor demo for one browser session on your PC. There are three fictional months, September through November 2026. Alex and Sam are example names that the developer can select to simulate either side. They are not signed-in users.

From the repository root, start the demo with the .NET 10 SDK and ASP.NET Core 10 runtime installed.

```powershell
dotnet run --project src/Finance.Web
```

Open [the dashboard](http://127.0.0.1:5186/) on the same computer. Stop a foreground run with Ctrl+C. If the demo is already running, use the existing instance. To stop a background preview on Windows, locate the Finance.Web process for this checkout in Task Manager and end it before rebuilding.

### Walk through one transaction

1. **Overview.** In November, Alex and Sam contributed $4,500.00 and recorded $2,869.60 in shared expenses. That leaves $1,630.40 of the month's contributions. The app does not know the actual bank balance or carry money forward.
2. **Add entry.** Leave the example at $25 for groceries. Preview shows the date, amount, category, member and type. Back lets you revise the entry. Confirm adds it once. The remaining amount falls to $1,605.40 and groceries rise to $530.80.
3. **Budgets.** Edit the November grocery limit to $500. The $30.80 warning means spending exceeded the plan. Editing a limit does not move any money. Switch to October and verify its $650 limit is unchanged.
4. **Activity.** Filter to contributions. These add money to the pool. Expenses take money out. The member on an expense means who recorded it, not who is owed a reimbursement.
5. **Reset.** Use the circular arrow beside Sample data or reload the page. All changes disappear. Another tab has its own sample state.

### Follow the code

| File | What to inspect |
| --- | --- |
| [Program.cs](../src/Finance.Web/Program.cs) | Sets up the local listener and interactive Blazor components. The demo uses temporary keys. |
| [DemoData.cs](../src/Finance.Web/DemoData.cs) | Creates a new fictional household history for each dashboard instance. |
| [EditorDialog.razor](../src/Finance.Web/EditorDialog.razor) | Collects entries, checks the date and amount, previews fields and applies confirmed changes. |
| [HouseholdMonth.cs](../src/Finance.Household/HouseholdMonth.cs) | Validates entries, adds integer CAD cents, and calculates the remaining pool and category totals. A contribution has no spending category. |
| [Dashboard.razor](../src/Finance.Web/Dashboard.razor) | Displays those calculated values, supports month selection and filters activity. |
| [Checks](../tests/Finance.Checks/Program.cs) | Exercises the household calculations and the existing personal ledger separately. |

The dependency path is Finance.Web → Finance.Household. The existing Finance.Cli → Finance.Core path handles personal CSVs and SQLite separately. The web project has no connection to that database. The demo runs on the server, so form edits can reach the local process before confirmation. Never enter private information in this shared interface.

```powershell
dotnet build FinanceManager.sln
dotnet run --project tests/Finance.Checks
```

## Phase 1.5 · Upgrade the runtime and prepare Windows hosting

All five projects now use .NET 10. The development profile listens on port 5186. The published app can run separately on port 5286, either in a terminal or as a Windows service. Only this PC can connect. Both instances still use fictional data held in memory. Installing the service is a separate administrator action.

Follow the [Windows hosting walkthrough](windows-service.md) to verify SDK selection, build, run the checks and test the published app. After registration, verify the service identity, startup mode, listener and behavior after restarting it.

## Phase 2 · Establish who can do what

Add individual sign-ins, household membership, invitations, read-only and edit permissions, and removal of access. Replace the selectable fictional member with identity from the signed-in session. Keep developer tools separate from household membership. Use a supported, patched runtime and HTTPS before enabling access from other devices.

**Verify** with two independent browser sessions and a third nonmember. Test allowed actions and denied direct requests, including revoked sessions, attempted changes to another user's identity, and access to a different household. Check Windows and Safari on the Mac before relying on cross-device access.

## Phase 3 · Save shared records reliably

Add durable household storage, changes and corrections, shared goals, and backup and restore. Model reimbursements separately from purchases. Provide a preview of what is shared and with whom. The person administering the shared server can inspect data that reaches it. Only explicitly shared data belongs there.

**Verify** by restarting, restoring an isolated backup, retrying a submission, and recording concurrent changes from both devices. Confirm a joint bill and a reimbursement count as one expense. Inspect logs and backups for unexpected information.

## Phase 4 · Protect each person's private finances

Start with independent personal tools on each owner's device. The shared app should work without importing any private statements. Evaluate a separately distributed private client, owner-controlled recovery, statement mappings and reconciliation against fabricated examples. Follow the [household privacy plan](household-privacy.md) before handling private records. A client that the developer can silently replace cannot provide the requested separation.

**Verify** with distinct synthetic records on each device. Only approved fields may leave the private client. Inspect server traffic, exports and recovery flows. Demonstrate that household administration cannot unlock private data.

## Phase 5 · Optional coaching

Provide permission-checked aggregate reviews and measurable goals. Use shared figures for household reviews. Keep personal reviews separately under each owner's control. The app must still support all normal budgeting tasks with AI disabled.

**Verify** that summaries reconcile to visible records, explain incomplete months, respect revocation and omit private data. Review an example together and trace each claim to a visible calculation.

For each phase, document the user problem, trace one change through the code, demonstrate a successful action and a failure case, and state what remains unavailable.
