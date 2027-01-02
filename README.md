# Finance Manager

A local-first C# and SQLite starter for importing chequing and credit-card transactions, seeing a monthly CAD summary, and exporting a small report. No bank login, cloud sync, or paid service is required. The older DuckDB/Parquet and Python reporting design is a possible later phase, not a dependency of this starter.

## Household dashboard · Phase 3.1

Use [separate household sign-ins](docs/household-access.md) for shared budgeting. The personal CLI still has no user isolation. Keep each person's private ledger on their own device and out of the web app. See the [privacy plan](docs/household-privacy.md).

Install the [.NET 10 x64 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). The repository selects stable SDK 10.0.405 or a newer patch in the 10.0.4xx band.

On Windows, check the local development certificate with `dotnet dev-certs https --check --trust`. If needed, use `dotnet dev-certs https --trust` and review the Windows prompt for the localhost development certificate.

Run `dotnet run --project src/Finance.Web` and open [the sign-in page](https://localhost:7186/) in Chrome on this PC. Choose **Create household**, then use **Members** to invite a second test user. Optional co-ownership, access history and one-time recovery codes are available. Set up your personal recovery code in **Settings**. Accounts and permissions persist.

**Sample activity** is the default. Its entries and budgets reset on restart. The [saved ledger](https://localhost:7186/ledger) starts empty and stores shared expenses, contributions and monthly budgets in SQLite. An owner resetting the samples cannot clear the saved ledger. **Use fictional amounts while correction and backup tools are in development.** Read the [storage walkthrough](docs/household-access.md#phase-31--saved-ledger) before upgrading.

The [developer walkthrough](docs/development-roadmap.md) traces a grocery expense and covers the next phases. The [Windows hosting guide](docs/windows-service.md) covers the optional HTTPS service on port 5286. By default, only this PC can connect.

## Personal CLI quickstart

With the .NET 10 SDK installed, run these commands from the repository root. The demo uses fabricated statements and a separate database. Keep real imports in a different file, such as `data/finance.db`.

```text
dotnet build FinanceManager.sln
dotnet run --project src/Finance.Cli -- import data/demo.db chequing samples/synthetic/chequing.csv --dry-run
dotnet run --project src/Finance.Cli -- import data/demo.db chequing samples/synthetic/chequing-october.csv
dotnet run --project src/Finance.Cli -- import data/demo.db credit-card samples/synthetic/credit-card-october.csv
dotnet run --project src/Finance.Cli -- import data/demo.db chequing samples/synthetic/chequing.csv
dotnet run --project src/Finance.Cli -- import data/demo.db credit-card samples/synthetic/credit-card.csv
dotnet run --project src/Finance.Cli -- review data/demo.db 2026-11 --goal 2700
dotnet run --project src/Finance.Cli -- report data/demo.db 2026-11
dotnet run --project src/Finance.Cli -- export data/demo.db 2026-11 exports/demo
dotnet run --project tests/Finance.Checks
```

Expected report: **CAD 3,980.00 income, 1,294.70 net spending, 2,685.30 surplus**. Two credit-card payment legs are excluded. The grocery refund reduces grocery spending to 64.20. Repeat the imports to see exact-file deduplication.

## Monthly review with an assistant

Ask “Review November against October. What changed, what should I check, and how close was I to my monthly surplus target?” The assistant can run the following command locally. Replace the demo path, month and example target with your own, or omit `--goal`.

```text
dotnet run --project src/Finance.Cli -- review data/demo.db 2026-11 --goal 2700 --json
```

In the demo, spending fell **CAD 45.30**. Dining fell 40.00 and net groceries fell 35.80, partly offset by 30.50 in software. The surplus was **14.70 below** the example goal. Check whether the software charge repeats before treating it as an ongoing cost. A single month cannot establish a trend.

- The review reads the ledger without modifying it. Omit `--json` for plain text. JSON uses integer CAD cents. Changes equal current minus previous calendar month. A negative spending change means lower net spending. A negative goal difference means a shortfall. The goal applies only to this run.
- Check account coverage, excluded transfers and uncategorized rows first. Missing months have null totals. Changes are omitted when either month is empty, contains only transfers, or has a different set of active accounts. A quiet account can trigger this check. The same accounts can still have gaps. Use complete statement periods.
- Goal assessment is withheld when there is no income, a previously active account is absent, or current transfers are unmatched. Surplus is recorded income less net spending. It does not measure actual savings, debt reduction, account balances or available cash.
- JSON includes category labels and financial totals. It omits descriptions, account aliases, transaction IDs and individual transactions. Use generic labels. The CLI sends nothing to an AI service. Information included in a chat becomes part of that conversation.
- `report` and `export` now reject a month with no imported rows. Existing export files are left in place on failure.

## CSV contract and guardrails

The included parser expects a **normalized CSV**, not untouched TD bank files. The header is `date,description,amount,currency,type,category,transaction_id`. Use posted dates in `yyyy-MM-dd`, CAD amounts with a dot decimal separator and at most cents precision, and one of `income`, `expense`, `refund`, or `transfer`. Expenses are negative, income/refunds are positive, and transfer legs may have either sign. Category and a source transaction ID may be blank. Use an account alias, not an account number.

- The dry run checks the file format without opening a database; it does not compare with existing imports.
- Exact files are deduplicated per account; overlapping rows with the same stable transaction ID are reused when their contents agree. A conflict or detectable overlap without stable IDs aborts the batch rather than dropping purchases. Use non-overlapping date ranges for exports without IDs.
- Mark transfers explicitly. Opposite, same-amount legs on different accounts within three days are paired for reporting only if mutually unique. Unmatched legs are excluded and counted as a warning. No attempt is made to infer transfers from arbitrary purchase amounts.
- A summary is not a statement balance. Coverage is always marked **unverified** because v1 does not know which account statements are missing. An expense refund is applied to its stated category in its posting month.
- Default export includes category totals, not raw descriptions, transaction IDs, or account aliases. Use generic category labels; they are part of the export.

## Layout and next step

- `src/Finance.Core`: CSV normalization, SQLite ledger and summary export.
- `src/Finance.Cli`: import, report and export commands.
- `src/Finance.Web` and `src/Finance.Household` provide sign-in, household permissions and the shared sample dashboard.
- `tests/Finance.Checks` covers the ledger and household calculations. `tests/Finance.WebChecks` exercises household access with a temporary database.
- `samples/synthetic`: only committed finance data; all rows are fabricated.

**Next for the CLI** — map real TD chequing and credit-card formats against redacted headers, then add a review queue. This branch does not implement bank-specific adapters, a desktop UI, subscription detection, or scheduled ingestion. Keep raw statements, local databases, secrets, and real exports out of Git.
