using Finance.Core;
using Microsoft.Data.Sqlite;

try
{
    if (args is [] or ["--help"] or ["-h"])
    {
        Console.WriteLine("""
            Finance Manager (local CAD)
              import <db> <account-alias> <csv> [--dry-run]
              report <db> <yyyy-MM>
              review <db> <yyyy-MM> [--goal <monthly-surplus-CAD>] [--json]
              export <db> <yyyy-MM> <output-directory>
            """);
        return 0;
    }

    switch (args)
    {
        case ["import", var dryDb, var dryAccount, var dryCsv, "--dry-run"]:
            var preview = StatementCsv.Parse(dryCsv);
            Console.WriteLine($"Preview: {preview.Rows.Count} valid CAD transaction rows for {dryAccount}. No database changes.");
            return 0;
        case ["import", var importDb, var account, var csv]:
            var result = new Ledger(importDb).Import(account, StatementCsv.Parse(csv));
            Console.WriteLine($"Added {result.Added}; already imported {result.Reused}." +
                (result.DuplicateFile ? " File was already imported for this account." : ""));
            return 0;
        case ["review", var reviewDb, var reviewMonth, .. var options]:
            ReviewCommand.Run(new Ledger(reviewDb), reviewMonth, options);
            return 0;
        case ["report", var reportDb, var month]:
            var report = new Ledger(reportDb).Report(month);
            Console.WriteLine($"{report.Month} CAD | coverage unverified");
            Console.WriteLine($"Income: {Ledger.Money(report.Income)}");
            Console.WriteLine($"Net spending: {Ledger.Money(report.Spending)}");
            Console.WriteLine($"Cash-flow surplus: {Ledger.Money(report.Surplus)}");
            Console.WriteLine($"Transfer rows excluded: {report.Transfers} ({report.UnmatchedTransfers} unmatched)");
            foreach (var (category, cents) in report.Categories)
                Console.WriteLine($"  {category}: {Ledger.Money(cents)}");
            return 0;
        case ["export", var exportDb, var exportMonth, var output]:
            var path = Ledger.ExportSummary(new Ledger(exportDb).Report(exportMonth), output);
            Console.WriteLine($"Exported {path}");
            return 0;
        default:
            Console.Error.WriteLine("Invalid arguments. Run with --help.");
            return 2;
    }
}
catch (Exception ex) when (ex is ArgumentException or FormatException or IOException or SqliteException or OverflowException)
{
    Console.Error.WriteLine($"Finance Manager: {ex.Message}");
    return 1;
}
