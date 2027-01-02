using System.Globalization;
using Finance.Core;
using Finance.Household;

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

    Run("monthly review explains the surplus change without transaction details", () =>
    {
        var demo = new Ledger(Path.Combine(dir, "review.db"));
        demo.Import("private-debit", cheq);
        demo.Import("private-credit", card);
        demo.Import("private-debit", StatementCsv.Parse(Path.Combine(samples, "chequing-october.csv")));
        demo.Import("private-credit", StatementCsv.Parse(Path.Combine(samples, "credit-card-october.csv")));
        var review = demo.Review("2026-11", 270000);
        Check(review.Change == new MonthChange(0, -4530, 4530), "Monthly change disagrees.");
        Check(review.Goal?.SurplusMinusTargetCents == -1470, "Goal gap disagrees.");
        Check(review.Categories.SequenceEqual(new CategoryReview[] {
            new("Dining", 0, -4000), new("Groceries", 6420, -3580),
            new("Software", 3050, 3050), new("Housing", 120000, 0)
        }), "Missing, new or refunded category was misrepresented.");
        var json = System.Text.Json.JsonSerializer.Serialize(review);
        Check(!json.Contains("private-") && !json.Contains("Example") && !json.Contains("card-03"),
            "Sensitive source fields exposed.");
    });
    Run("missing months do not become zero spending or false trends", () =>
    {
        var one = new Ledger(Path.Combine(dir, "one.db"));
        one.Import("card", card);
        var missing = one.Review("2026-12", 500);
        Check(missing.Current is { Rows: 0, NetSpendingCents: null } && missing.Change is null &&
            missing.Goal?.SurplusMinusTargetCents is null, "An empty month produced figures.");
        var first = one.Review("2026-11", 500);
        Check(first.Change is null && first.Categories.All(c => c.ChangeCents is null) &&
            first.Current.UnmatchedTransfers == 1 && first.Goal?.AssessmentSkipped is not null,
            "A missing baseline or missing pay was ignored.");
        try { one.Report("2026-12"); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("An empty report could be exported as zero.");
    });
    Run("different accounts with the same count block a misleading comparison and goal", () =>
    {
        var mix = new Ledger(Path.Combine(dir, "mix.db"));
        mix.Import("account-a", FileWith("old", "2026-12-01,Pay,800,CAD,income,,a\n"));
        mix.Import("account-b", FileWith("new", "2027-01-01,Pay,900,CAD,income,,b\n"));
        var review = mix.Review("2027-01", 50000);
        Check(review.Previous.Month == "2026-12" && review.Change is null &&
            review.ComparisonSkipped is not null && review.Goal?.AssessmentSkipped is not null,
            "Account changes were mistaken for progress.");
    });
    Run("real zero spending, uncategorized rows and matched goal are preserved", () =>
    {
        var same = new Ledger(Path.Combine(dir, "zero.db"));
        same.Import("account", FileWith("zero",
            "2026-12-03,Pay,500,CAD,income,,p1\n2027-01-02,Pay,500,CAD,income,,p2\n" +
            "2027-01-03,Purchase,-5,CAD,expense,,e1\n2027-01-04,Return,5,CAD,refund,,r1\n"));
        var review = same.Review("2027-01", 50000);
        Check(review.Current is { UncategorizedRows: 2, NetSpendingCents: 0 } &&
            review.Goal?.SurplusMinusTargetCents == 0 && review.Change?.NetSpendingCents == 0,
            "A real zero was confused with a missing month.");
    });
    Run("a competing transfer six days after month end prevents a false match", () =>
    {
        var edge = new Ledger(Path.Combine(dir, "edge.db"));
        edge.Import("a", FileWith("ends", "2027-01-31,Payment,-20,CAD,transfer,,a\n2027-02-06,Payment,-20,CAD,transfer,,b\n"));
        edge.Import("b", FileWith("middle", "2027-02-03,Received,20,CAD,transfer,,c\n"));
        Check(edge.Report("2027-01").UnmatchedTransfers == 1 && edge.Report("2027-02").UnmatchedTransfers == 2,
            "Different months disagree about the same transfer.");
        Check(edge.Review("2027-02").Change is null, "Transfers alone implied spending history.");
    });

    Run("shared contributions, expenses and budget limits stay distinct", () =>
    {
        var date = new DateOnly(2026, 11, 1);
        var pool = new HouseholdMonth(date);
        pool.Add(new Entry(date, 5000, Member.Alex, null));
        pool.Add(new Entry(date, 2500, Member.Sam, null));
        pool.SetLimit(Category.Groceries, 9000);
        pool.Add(new Entry(date.AddDays(1), 8012, Member.Sam, Category.Groceries));
        pool.SetLimit(Category.Groceries, 6000);
        Check(pool.Contributions == 7500 && pool.Contributed(Member.Sam) == 2500 &&
            pool.Spent(Category.Groceries) == 8012 && pool.Expenses == 8012 &&
            pool.Budget == 6000 && pool.Remaining == -512, "Shortfall, budget or category total disagrees.");
        Check(pool.Entries.First().Category == Category.Groceries, "Newest expense is missing.");
    });
    Run("household months reject invalid entries without changing totals", () =>
    {
        var month = new HouseholdMonth(new DateOnly(2028, 2, 15));
        var valid = new Entry(new DateOnly(2028, 2, 29), 99, Member.Sam, Category.Transport);
        month.Add(valid);
        foreach (var bad in new[] { valid with { Cents = 0 }, valid with { Cents = -1 },
            valid with { Date = valid.Date.AddDays(1) }, valid with { Member = new Member("") } })
        {
            try { month.Add(bad); }
            catch (ArgumentException) { continue; }
            throw new InvalidOperationException("Invalid shared entry accepted.");
        }
        Check(month.Expenses == 99 && month.Entries.Count() == 1, "Rejected entries changed spending.");
    });

    Console.WriteLine($"{passed} checks passed.");
    return 0;
}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    Directory.Delete(dir, recursive: true);
}
