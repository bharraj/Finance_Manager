using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Finance.Core;

public sealed record ImportResult(int Added, int Reused, bool DuplicateFile);
public sealed record MonthlyReport(string Month, long Income, long Spending,
    IReadOnlyDictionary<string, long> Categories, int Transfers, int UnmatchedTransfers)
{
    public long Surplus => checked(Income - Spending);
}

public sealed class Ledger
{
    private readonly string database;
    public Ledger(string databasePath) => database = Path.GetFullPath(databasePath);
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS import_batch (
            id INTEGER PRIMARY KEY,
            account TEXT NOT NULL,
            file_hash TEXT NOT NULL,
            imported_utc TEXT NOT NULL,
            UNIQUE(account, file_hash)
        );
        CREATE TABLE IF NOT EXISTS ledger_entry (
            id INTEGER PRIMARY KEY,
            batch_id INTEGER NOT NULL REFERENCES import_batch(id),
            account TEXT NOT NULL,
            posted TEXT NOT NULL,
            description TEXT NOT NULL,
            cents INTEGER NOT NULL CHECK(cents <> 0),
            kind TEXT NOT NULL CHECK(kind IN ('Income', 'Expense', 'Refund', 'Transfer')),
            category TEXT NOT NULL,
            bank_id TEXT,
            source_line INTEGER NOT NULL,
            UNIQUE(account, bank_id)
        );
        CREATE INDEX IF NOT EXISTS idx_entry_posted ON ledger_entry(posted);
        """;

    private SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(database)!);
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = database, ForeignKeys = true
        }.ToString());
        connection.Open();
        try
        {
            using var schema = connection.CreateCommand();
            schema.CommandText = Schema;
            schema.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static SqliteCommand Command(SqliteConnection db, SqliteTransaction? tx, string sql,
        params (string Key, object? Value)[] values)
    {
        var command = db.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        foreach (var (key, value) in values) command.Parameters.AddWithValue(key, value ?? DBNull.Value);
        return command;
    }

    public ImportResult Import(string account, ParsedStatement statement)
    {
        if (string.IsNullOrWhiteSpace(account)) throw new ArgumentException("Use a non-sensitive account alias.");
        account = account.Trim().ToLowerInvariant();
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var batch = Command(db, tx, """
            INSERT INTO import_batch(account, file_hash, imported_utc) VALUES ($a, $hash, $time)
            ON CONFLICT(account, file_hash) DO NOTHING RETURNING id;
            """, ("$a", account), ("$hash", statement.FileHash), ("$time", DateTimeOffset.UtcNow.ToString("O")));
        var batchId = batch.ExecuteScalar();
        if (batchId is null) return new(0, statement.Rows.Count, true);

        var added = 0;
        foreach (var row in statement.Rows)
        {
            var posted = row.Posted.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (row.BankId is not null)
            {
                using var prior = Command(db, tx, """
                    SELECT posted, description, cents, kind, category FROM ledger_entry
                    WHERE account=$a AND bank_id=$bank;
                    """, ("$a", account), ("$bank", row.BankId));
                using var old = prior.ExecuteReader();
                if (old.Read())
                {
                    if (old.GetString(0) != posted || old.GetString(1) != row.Description ||
                        old.GetInt64(2) != row.Cents || old.GetString(3) != row.Kind.ToString() ||
                        old.GetString(4) != row.Category)
                        throw new FormatException($"Line {row.SourceLine}: this transaction ID already has different values. Import rolled back.");
                    continue;
                }
            }
            using var overlap = Command(db, tx, """
                SELECT 1 FROM ledger_entry WHERE account=$a AND batch_id<>$batch
                    AND posted=$date AND description=$desc AND cents=$cents
                    AND (bank_id IS NULL OR $bank IS NULL) LIMIT 1;
                """, ("$a", account), ("$batch", batchId), ("$date", posted), ("$desc", row.Description),
                ("$cents", row.Cents), ("$bank", row.BankId));
            if (overlap.ExecuteScalar() is not null)
                throw new FormatException($"Line {row.SourceLine}: possible overlapping transaction without a stable ID. Use non-overlapping exports or resolve IDs. Import rolled back.");
            using var insert = Command(db, tx, """
                INSERT INTO ledger_entry(batch_id, account, posted, description, cents, kind, category, bank_id, source_line)
                VALUES ($batch, $a, $posted, $desc, $cents, $kind, $cat, $bank, $line);
                """, ("$batch", batchId), ("$a", account), ("$posted", posted), ("$desc", row.Description),
                ("$cents", row.Cents), ("$kind", row.Kind.ToString()), ("$cat", row.Category),
                ("$bank", row.BankId), ("$line", row.SourceLine));
            added += insert.ExecuteNonQuery();
        }
        tx.Commit();
        return new(added, statement.Rows.Count - added, false);
    }

    private static DateOnly ParseMonth(string month)
    {
        if (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var first))
            throw new ArgumentException("Use a report month in yyyy-MM format.");
        return first;
    }

    private SqliteConnection OpenForReading()
    {
        if (!File.Exists(database)) throw new ArgumentException("Database not found; import a CSV first.");
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = database, Mode = SqliteOpenMode.ReadOnly
        }.ToString());
        db.Open();
        return db;
    }

    public MonthlyReport Report(string month)
    {
        var first = ParseMonth(month);
        using var db = OpenForReading();
        return ReadMonth(db, null, first).Report
            ?? throw new ArgumentException($"No transactions imported for {month}. Check statement coverage.");
    }

    public MonthlyReview Review(string month, long? surplusGoalCents = null)
    {
        var first = ParseMonth(month);
        if (first == DateOnly.MinValue) throw new ArgumentException("Review requires a previous calendar month.");
        using var db = OpenForReading();
        using var tx = db.BeginTransaction(deferred: true);
        var current = ReadMonth(db, tx, first);
        var previous = ReadMonth(db, tx, first.AddMonths(-1));
        return MonthlyReview.Create(current, previous, surplusGoalCents);
    }

    private static MonthActivity ReadMonth(SqliteConnection db, SqliteTransaction? tx, DateOnly first)
    {
        var month = first.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        // A transfer on day 31 can match three days later, with a rival another three days out.
        using var query = Command(db, tx, """
            SELECT account, posted, cents, kind, category FROM ledger_entry
            WHERE substr(posted, 1, 7) = $m
               OR (kind = 'Transfer' AND ABS(julianday(posted) - julianday($start)) <= 36)
            ORDER BY posted, id;
            """, ("$m", month), ("$start", first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        using var reader = query.ExecuteReader();
        var accounts = new HashSet<string>(StringComparer.Ordinal);
        int rows = 0, uncategorized = 0;
        long income = 0;
        var categories = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var transfers = new List<(string Account, DateOnly Date, long Cents)>();
        while (reader.Read())
        {
            var posted = reader.GetString(1);
            var cents = reader.GetInt64(2);
            var kind = Enum.Parse<EntryKind>(reader.GetString(3));
            if (posted.StartsWith(month, StringComparison.Ordinal))
            {
                rows++;
                accounts.Add(reader.GetString(0));
            }
            if (kind == EntryKind.Transfer)
            {
                transfers.Add((reader.GetString(0), DateOnly.ParseExact(posted, "yyyy-MM-dd", CultureInfo.InvariantCulture), cents));
                continue;
            }
            if (kind == EntryKind.Income) income = checked(income + cents);
            else
            {
                var category = reader.GetString(4);
                if (category.Equals("Uncategorized", StringComparison.OrdinalIgnoreCase)) uncategorized++;
                categories[category] = checked(categories.GetValueOrDefault(category) - cents);
            }
        }

        // Mutual uniqueness avoids pairing two payments to a single candidate.
        int[] Candidates(int i) => Enumerable.Range(0, transfers.Count).Where(j =>
            transfers[i].Account != transfers[j].Account && transfers[i].Cents == -transfers[j].Cents &&
            Math.Abs(transfers[i].Date.DayNumber - transfers[j].Date.DayNumber) <= 3).ToArray();
        var total = 0;
        var unmatched = 0;
        for (var i = 0; i < transfers.Count; i++)
        {
            if (transfers[i].Date.Year != first.Year || transfers[i].Date.Month != first.Month) continue;
            total++;
            var candidates = Candidates(i);
            if (candidates.Length != 1 || Candidates(candidates[0]).Length != 1) unmatched++;
        }
        var report = rows == 0 ? null : new MonthlyReport(month, income, categories.Values.Sum(), categories, total, unmatched);
        return new(month, report, accounts, rows, uncategorized);
    }

    public static string ExportSummary(MonthlyReport report, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var path = Path.Combine(outputDirectory, $"{report.Month}-summary.csv");
        var csv = new StringBuilder("month,currency,row_type,label,amount,coverage\n");
        void Add(string type, string label, long cents) => csv.Append(
            $"{report.Month},CAD,{type},{Escape(label)},{Money(cents)},unverified\n");
        Add("total", "Income", report.Income);
        Add("total", "Net spending", report.Spending);
        Add("total", "Cash-flow surplus", report.Surplus);
        foreach (var (category, cents) in report.Categories) Add("expense_category", category, cents);
        if (report.UnmatchedTransfers > 0)
            csv.Append($"{report.Month},CAD,warning,{Escape($"{report.UnmatchedTransfers} unmatched transfer rows (excluded)")},,unverified\n");
        File.WriteAllText(path, csv.ToString(), new UTF8Encoding(false));
        return path;
    }

    public static string Money(long cents) => (cents / 100m).ToString("0.00", CultureInfo.InvariantCulture);

    private static string Escape(string s)
    {
        if (s.Length > 0 && "=+-@\t\r\n".Contains(s[0])) s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
