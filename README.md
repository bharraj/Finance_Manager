# Personal Finance Analytics — Practical README (1‑page)

Local‑first, $0‑cost toolkit: **C#/.NET** ingests bank CSVs → **SQLite** → exports to **DuckDB/Parquet** → **Python** renders monthly HTML/PNG reports.

---

## TL;DR Quickstart

1. **Install**: .NET 8 SDK, Python 3.11+, Git.
2. **Clone & setup**

```bash
git clone <your-repo-url> finance-analytics && cd finance-analytics
python -m venv .venv && . .venv/Scripts/activate  # macOS/Linux: source .venv/bin/activate
pip install -r src/python/requirements.txt
```

3. **Create DB schema**

```bash
sqlite3 data/silver/finance.db < infra/scripts/create_sqlite_schema.sql
```

4. **Drop a statement** into `data/bronze/TD/2025-09/td_chequing_2025-09-05.csv`.
5. **Ingest & export**

```bash
dotnet run --project src/csharp/Finance.Ingestor -- --run-once
```

6. **Make a report**

```bash
python src/python/finance_py/reports.py --month 2025-09
# -> reports/2025-09/index.html
```

> Defaults are **local‑only**; alerts/cloud are off. No costs.

---

## Commands you’ll use

```bash
# Run ingest now (scan all new files)
dotnet run --project src/csharp/Finance.Ingestor -- --run-once

# Process a single file
dotnet run --project src/csharp/Finance.Ingestor -- --file path/to.csv

# Dry run (parse, no writes)
dotnet run --project src/csharp/Finance.Ingestor -- --dry-run

# Render latest month automatically (Python)
python src/python/finance_py/reports.py
```

---

## Minimal structure

```
finance-analytics/
├─ data/
│  ├─ bronze/      # raw bank CSVs
│  ├─ silver/      # SQLite db
│  └─ gold/        # DuckDB/Parquet
├─ infra/scripts/
│  └─ create_sqlite_schema.sql
├─ src/csharp/Finance.Ingestor/
└─ src/python/finance_py/
```

---

## Config (copy & tweak)

`.env.example` → `.env`

```ini
SQLITE_DB_PATH=data/silver/finance.db
DUCKDB_PATH=data/gold/finance.duckdb
BRONZE_DIR=data/bronze
BANKS_ENABLED=TD
ENABLE_SMTP=false
ENABLE_TELEGRAM=false
```

---

## Daily use

1. Export bank CSV → put in `data/bronze/<Bank>/YYYY-MM/`.
2. Run ingestor (Task Scheduler can run it daily).
3. Open `reports/YYYY-MM/index.html`.

---

## Troubleshooting (fast)

* **No rows?** Wrong parser → check CSV headers; try `--dry-run`.
* **Duplicates?** Same file twice; check `transaction.hash`.
* **Report empty?** Month filter doesn’t match data; run without `--month`.
* **DuckDB missing?** Ingest step failed; see `logs/`.
* **Paths wrong?** Confirm `.env` and `appsettings.json`.

---

## Notes

* Full architecture/details moved to `docs/ARCHITECTURE.md` (optional).
* License: MIT (change if you want).

