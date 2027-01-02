# Household access and storage on one PC

The household is a shared space. Every member can see the same household activity, budgets and member list. Roles determine who can change them. Personal dashboards and private file imports are outside this preview. Use made-up entries and test passwords.

## Take a five-minute tour

1. Start the app using the [README](../README.md) if needed. Open [Finance Manager](https://localhost:7186/) in Chrome on the Windows PC. Choose **Create household** and register a test owner. Pick a unique username and a password with at least 12 characters including an uppercase letter, a lowercase letter and a digit. Confirm the password. Set up recovery under **Settings** before signing out.
2. Open **Members**, select **Viewer** and choose **Create code**. Copy the code immediately. It appears once and works once within 24 hours. Anyone who has it can join. Keep it private or choose **Cancel code**. The app sends no email.
3. Open a separate Incognito window on this PC. Go to [Join with a code](https://localhost:7186/join), enter the code and create a different test user. As a viewer, check that you can see the budget but have no **Add entry** button.
4. In the owner's window, refresh **Members** and select **Make editor** for the second user. Refresh the second window. Record a fictional $25 grocery expense in November. Refresh the owner's **Activity** view to see the editor's username beside the entry.
5. In the owner's window, use **Make viewer**. Even an edit form opened before the change can no longer submit successfully. Choose **Remove** and reload the second window to verify access is gone. Removal cannot erase a page someone has already seen or remove their earlier shared entries.

Each account belongs to at most one household. A removed user can sign in with the existing account and redeem a fresh invitation. A separate **Create household** registration creates a different household. It grants no access to an existing one.

| Action | Viewer | Editor | Owner |
| --- | --- | --- | --- |
| Read shared activity, budgets and membership | Yes | Yes | Yes |
| Record contributions and expenses, set budgets | No | Yes | Yes |
| Create or cancel invitations, change member roles, remove members | No | No | Yes |
| Reset the household's sample activity | No | No | Yes |

## Phase 2.5 walkthrough with your existing accounts

1. **Set up recovery.** Each signed-in user opens [Settings](https://localhost:7186/settings), enters their own current password under Account recovery and saves the new code in their own password manager. Codes appear once. Replacing the code invalidates the previous one. No owner can issue a code for another account through the app.
2. **Test recovery on a test account.** Sign out, choose **Forgot password?**, supply the username and code, and enter a new password twice. Sign in again and generate a new recovery code. A successful reset consumes the code. A password change in Settings also invalidates old codes and signs out other sessions. Without a saved code or the current password, there is no self-service recovery.
3. **Try optional co-ownership.** As an owner, open [Members](https://localhost:7186/members), expand **Make co-owner**, enter your own password and confirm. Refresh the second session. Both owners have equal authority, including the ability to change or remove the other owner. An owner cannot demote or remove themselves. Use **Manage owner** and confirm your password to return the test member to Editor or Viewer.
4. **Review changes.** Only owners see **Access history**. It lists role changes, removals, invitations, joins and new household creation from Phase 2.5 onward. The log uses UTC and excludes passwords, codes and financial amounts. It cannot reconstruct earlier changes.
5. **Retry an entry.** Two submissions of the same form apply once. Opening a fresh form allows an identical legitimate purchase. If an editor loses permission before submitting, the server rejects the old form and provides a link back to the dashboard.

### Starting without an agreed expense split

Use a sample month to decide which costs you both consider shared. Start with a few categories, record each shared purchase once and compare spending with a joint budget. Contributions describe money put into the shared pool. They do not set a percentage or determine who owes whom. The current username identifies who entered the item. Separating the payer, funding account and reimbursements is planned for Phase 3. Keep personal statements and income outside this app.

## Phase 3.1 · Saved ledger

Start at **Sample activity** to explore the fictional household. Choose **Saved ledger** to open a separate, initially empty shared ledger for the current month on the Windows host. The arrows move between months. Activity and Budgets stay in the selected ledger. Check the selected mode whenever you return to the dashboard. Signing in opens the sample view.

1. Use test amounts. As an editor or owner, add a $300.50 contribution and a $75.25 grocery expense. The remaining amount should be $225.25. This describes a shared pool, not a bank balance or a debt between members.
2. Set a grocery budget of $250. Another member can refresh the same month to see the activity and limit. A viewer cannot submit changes. A second editor who tries to overwrite the limit from an older form must reopen the current budget.
3. Restart the app or reset the samples. The saved balance and grocery limit should stay the same. No sample entries are ever copied to the saved ledger.
4. Each entry records the account that submitted it. Removing a member preserves historical attribution. Anyone who joins later can see the full shared ledger. Do not put private records here. Editing or deleting saved purchases, routine backups and restoring records from the UI are outside Phase 3.1.

## What survives a restart

- The development database at `%LOCALAPPDATA%\FinanceManager\Development\access.db` stores usernames, password hashes, household membership, permissions, access events, invitation and recovery code hashes, and the shared ledger. The ledger table contains the financial amounts in readable form. Protect the directory including the adjacent `keys` folder. The published preview and the installed service each use [separate locations](windows-service.md).
- The server holds the three fictional months in memory for each household. Reloading reads the latest changes. Restarting the app resets all sample households. An owner's reset affects only their own household. Neither operation deletes accounts.
- The person administering Windows can inspect the server's data and change the code. Nothing private should be entered here. Each person should keep personal data in a tool they control. See [the privacy plan](household-privacy.md).

## Follow a request as the developer

1. [Program.cs](../src/Finance.Web/Program.cs) configures SQLite, ASP.NET Core Identity, HTTPS cookies and form validation. [AccessDb.cs](../src/Finance.Web/AccessDb.cs) defines the household and invitation records. [AccessSchema.cs](../src/Finance.Web/AccessSchema.cs) applies versioned EF Core migrations.
2. [Accounts.cs](../src/Finance.Web/Accounts.cs) saves a new membership and consumes its invitation in one transaction. Removing someone invalidates existing sign-ins. Five failed sign-in attempts trigger a ten-minute lockout.
3. [App.razor](../src/Finance.Web/App.razor) loads the signed-in member. [Members.razor](../src/Finance.Web/Members.razor) shows the actions available to that role. Source code access grants no special role in the web interface.
4. [HouseholdActions.cs](../src/Finance.Web/HouseholdActions.cs) checks the current membership and role again on submission. Usernames on new entries come from the account. A stale page cannot grant an old permission.
5. [SampleHouseholds.cs](../src/Finance.Web/SampleHouseholds.cs) keeps changes separate by household and remembers used form IDs per member for the lifetime of the preview. For saved activity, [SharedLedger.cs](../src/Finance.Web/SharedLedger.cs) writes the entry and submission ID in the same transaction as the role check. A unique database index covers household, author and submission ID. Each budget change creates a revision. The latest revision per month and category determines the limit. [HouseholdMonth.cs](../src/Finance.Household/HouseholdMonth.cs) calculates totals in cents. See the [worked example](development-roadmap.md).

### Database upgrades

Stop the old process before launching the new version. For an unversioned Phase 2 database, startup checks the schema against the first migration. A mismatch stops startup. A match creates a SQLite backup named `access.db.phase2-<id>.db` alongside the original. Protect that copy like the original. It contains the old account data and may include readable invitation codes. The upgrade hashes outstanding invitation codes, records the baseline and applies the next migration. When an existing versioned database needs an upgrade, startup saves a sibling copy named `access.db.before-upgrade-<id>.db`. This snapshot is for migration recovery only. It does not protect records added afterward or replace an independent backup. Never start the old version against the upgraded database.

To work on migrations, run `dotnet tool restore` from the repository root. The design-time factory uses in-memory SQLite. Run `dotnet ef migrations has-pending-model-changes --project src/Finance.Web` after model changes. The app upgrades its configured database on startup. Review generated migrations before launching against any existing data.

Run `dotnet run --project tests/Finance.WebChecks` for the [integration checks](../tests/Finance.WebChecks/Program.cs). They use isolated HTTP clients and a disposable database. They cover migration, permissions, single-use invitations, concurrent redemption, access history pagination, conflicting co-owner changes, recovery and duplicate financial submissions. The negative tests deliberately send missing and expired form credentials. Antiforgery warnings are expected during those checks. These checks do not exercise Windows certificate trust, an installed service or Safari on a Mac. The [hosting guide](windows-service.md) explains those separate steps.

### Automated Chrome walkthrough

Run `dotnet run --project tests/Finance.BrowserChecks` from the repository root on a development PC with Chrome, the .NET 10 SDK and a trusted ASP.NET Core development certificate. This optional [Playwright check](../tests/Finance.BrowserChecks/Program.cs) is separate from the solution build.

The check launches a separate HTTPS server with a temporary SQLite database and two isolated Chrome sessions. It leaves the development preview, existing accounts and system clipboard alone. A test clipboard captures the value sent by the copy button.

The [browser scenarios](../tests/Finance.BrowserChecks/HouseholdTour.cs) cover password recovery and changes, revocation of earlier sessions and recovery codes, invitation cancellation and reuse, co-owner promotion and demotion, and owner-only access history. The editor records a fictional $100 expense and sets an $800 budget. After a downgrade, the open $500 expense form must return a readable HTTP 403 and leave the totals unchanged.

The test removes and readmits the member as a Viewer, then restarts only its own server. It checks that accounts, permissions, history, saved entries and budgets survive while sample activity resets. It also retries a saved purchase with the same form ID after restart and checks that the balance is unchanged. A final Editor invitation checks that the new role comes from the latest invitation.
