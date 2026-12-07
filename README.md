# Finance Manager

A local-first C# and SQLite starter for importing chequing and credit-card transactions, seeing a monthly CAD summary, and exporting a small report. No bank login, cloud sync, or paid service is required. The older DuckDB/Parquet and Python reporting design is a possible later phase, not a dependency of this starter.

## Quickstart

Install the **.NET 8 SDK**, then run these commands from the repository root in PowerShell or a shell. These samples are fabricated; do not use real bank data until you’ve confirmed your CSV mapping.

```text
dotnet build FinanceManager.sln
dotnet run --project src/Finance.Cli -- import data/finance.db chequing samples/synthetic/chequing.csv --dry-run
dotnet run --project src/Finance.Cli -- import data/finance.db chequing samples/synthetic/chequing.csv
dotnet run --project src/Finance.Cli -- import data/finance.db credit-card samples/synthetic/credit-card.csv
dotnet run --project src/Finance.Cli -- report data/finance.db 2026-11
dotnet run --project src/Finance.Cli -- export data/finance.db 2026-11 exports
dotnet run --project tests/Finance.Checks
```

Expected report: **CAD 3,980.00 income, 1,294.70 net spending, 2,685.30 surplus**. Two credit-card payment legs are excluded. The grocery refund reduces grocery spending to 64.20. Repeat the imports to see exact-file deduplication.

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
- `tests/Finance.Checks`: executable assertions, no test runner needed.
- `samples/synthetic`: only committed finance data; all rows are fabricated.

**Next:** map real TD chequing and credit-card formats against redacted headers, then add a review queue. This branch does not implement bank-specific adapters, a desktop UI, subscription detection, or scheduled ingestion. Keep raw statements, local databases, secrets, and real exports out of Git.
