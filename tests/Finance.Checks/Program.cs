using System.Globalization;
using Finance.Core;

var dir = Path.Combine(Path.GetTempPath(), "finance-checks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dir);
var passed = 0;
void Run(string title, Action action)
{
    action();
    Console.WriteLine($"PASS: {title}");
    passed++;
}
static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
static void Reject(Action action)
{
    try { action(); }
    catch (FormatException) { return; }
    throw new InvalidOperationException("Expected the input to be rejected.");
}
var samples = Path.Combine(AppContext.BaseDirectory, "samples");
var cheq = StatementCsv.Parse(Path.Combine(samples, "chequing.csv"));
var card = StatementCsv.Parse(Path.Combine(samples, "credit-card.csv"));
const string header = "date,description,amount,currency,type,category,transaction_id\n";
ParsedStatement FileWith(string name, string rows)
{
    var p = Path.Combine(dir, name + ".csv");
    File.WriteAllText(p, header + rows);
    return StatementCsv.Parse(p);
}
try
{
    var ledger = new Ledger(Path.Combine(dir, "finance.db"));

    Run("seven-row reconciliation", () =>
    {
        Check(ledger.Import("chequing", cheq).Added == 3, "Expected three chequing entries.");
        Check(ledger.Import("card", card).Added == 4, "Expected four card entries.");
        var m = ledger.Report("2026-11");
        Check(m.Income == 398000 && m.Spending == 129470 && m.Surplus == 268530, "Monthly totals disagree.");
        Check(m.Categories["Groceries"] == 6420 && m.Transfers == 2 && m.UnmatchedTransfers == 0,
            "Refund or transfer was not handled correctly.");
    });
    Run("exact re-import and overlapping stable IDs", () =>
    {
        Check(ledger.Import("CHEQUING", cheq).DuplicateFile && ledger.Import("card", card).DuplicateFile, "Repeat must be idempotent.");
        var overlaps = FileWith("overlap", "2026-11-12,Example software,-30.50,CAD,expense,Software,card-03\n");
        var result = ledger.Import("card", overlaps);
        Check(result.Added == 0 && result.Reused == 1 && ledger.Report("2026-11").Spending == 129470,
            "Stable ID overlap changed totals.");
    });
    Run("conflicting stable ID rolls back the batch", () =>
    {
        var conflict = FileWith("conflict", "2026-11-14,New row,-1.00,CAD,expense,Software,new-id\n" +
            "2026-11-12,Example software,-31.50,CAD,expense,Software,card-03\n");
        Reject(() => ledger.Import("card", conflict));
        Check(ledger.Report("2026-11").Spending == 129470, "A partial batch was committed.");
    });
    Run("identical purchases without IDs are kept within one file; ambiguous overlap is rejected", () =>
    {
        var draft = new Ledger(Path.Combine(dir, "overlap.db"));
        const string row = "2026-11-19,Same store,-7.00,CAD,expense,Groceries,\n";
        Check(draft.Import("card", FileWith("twopurchases", row + row)).Added == 2, "Legitimate twins were lost.");
        Reject(() => draft.Import("card", FileWith("ambiguous", row)));
        Check(draft.Report("2026-11").Spending == 1400, "An ambiguous overlap changed totals.");
    });
    Run("mutually ambiguous transfers are not paired", () =>
    {
        var other = FileWith("extra-payment", "2026-11-20,Second payment,500.00,CAD,transfer,,\n");
        ledger.Import("other-credit", other);
        var m = ledger.Report("2026-11");
        Check(m.UnmatchedTransfers == 3 && m.Spending == 129470, "Ambiguous transfers must be surfaced without affecting spending.");
    });
    Run("transfer can post across calendar months", () =>
    {
        var cross = new Ledger(Path.Combine(dir, "cross.db"));
        cross.Import("cheq", FileWith("dec", "2026-12-31,Payment,-50,CAD,transfer,,x1\n"));
        cross.Import("card", FileWith("jan", "2027-01-02,Payment,50,CAD,transfer,,y1\n"));
        Check(cross.Report("2026-12").UnmatchedTransfers == 0 && cross.Report("2027-01").UnmatchedTransfers == 0, "Cross-month transfer not recognized.");
    });
    Run("invalid dates, currencies, and cent precision are rejected", () =>
    {
        Reject(() => FileWith("bad-date", "2026-11-31,Sample,-5,CAD,expense,Other,\n"));
        Reject(() => FileWith("bad-currency", "2026-11-12,Sample,-5,USD,expense,Other,\n"));
        Reject(() => FileWith("bad-precision", "2026-11-12,Sample,-5.001,CAD,expense,Other,\n"));
        Reject(() => FileWith("bad-sign", "2026-11-12,Sample,5,CAD,expense,Other,\n"));
    });
    Run("summary export is private and independent of system locale", () =>
    {
        var m = ledger.Report("2026-11");
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-CA");
            var csv = File.ReadAllText(Ledger.ExportSummary(m, dir));
            Check(csv.Contains("1294.70") && csv.Contains("unmatched transfer"), "Totals or warning missing.");
            Check(!csv.Contains("card-03") && !csv.Contains("Example Grocery") && !csv.Contains("other-credit"),
                "Local transaction detail leaked in summary.");
        }
        finally { CultureInfo.CurrentCulture = old; }
    });

    Console.WriteLine($"{passed} checks passed.");
    return 0;
}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    Directory.Delete(dir, recursive: true);
}
