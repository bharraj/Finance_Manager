using System.Globalization;
using System.Text.Json;
using Finance.Core;

internal static class ReviewCommand
{
    public static void Run(Ledger ledger, string month, string[] options)
    {
        long? goal = null;
        var json = false;
        for (var i = 0; i < options.Length; i++)
        {
            if (options[i] == "--json" && !json) json = true;
            else if (options[i] == "--goal" && goal is null && i + 1 < options.Length)
            {
                var value = options[++i];
                var point = value.IndexOf('.');
                if ((point >= 0 && value.Length - point > 3) ||
                    !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var cad)
                    || cad > long.MaxValue / 100m)
                    throw new ArgumentException("Use a nonnegative CAD goal in whole cents, e.g. --goal 500.00.");
                goal = (long)(cad * 100m);
            }
            else throw new ArgumentException("Use review <db> <yyyy-MM> [--goal <CAD>] [--json].");
        }

        var review = ledger.Review(month, goal);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(review, new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                WriteIndented = true
            }));
            return;
        }

        var current = review.Current;
        Console.WriteLine($"{month} CAD | coverage unverified | check all statements before relying on totals");
        PrintActivity(current);
        PrintActivity(review.Previous);
        if (review.ComparisonSkipped is string reason) Console.WriteLine($"Comparison skipped: {reason}");
        if (current.Rows == 0) return;
        Console.WriteLine($"Income: {Ledger.Money(current.IncomeCents!.Value)}");
        Console.WriteLine($"Net spending: {Ledger.Money(current.NetSpendingCents!.Value)}");
        Console.WriteLine($"Surplus: {Ledger.Money(current.SurplusCents!.Value)} (income less net spending, not a balance)");
        if (review.Goal is { } target)
        {
            var progress = target.SurplusMinusTargetCents switch
            {
                null => target.AssessmentSkipped,
                0 => "on target",
                long gap when gap < 0 => $"{Ledger.Money(checked(-gap))} below target",
                long gap => $"{Ledger.Money(gap)} above target"
            };
            Console.WriteLine($"Monthly surplus goal: {Ledger.Money(target.TargetCents)} | {progress}");
        }
        if (review.Change is { } change)
            Console.WriteLine($"Change from {review.Previous.Month}: income {Signed(change.IncomeCents)}, " +
                $"net spending {Signed(change.NetSpendingCents)}, surplus {Signed(change.SurplusCents)}");
        if (review.Categories.Count > 0)
            Console.WriteLine(review.Change is null ? "Net spending by category:" : "Net spending by category (change from previous month):");
        foreach (var category in review.Categories)
        {
            var delta = category.ChangeCents is long cents ? $" ({Signed(cents)})" : "";
            Console.WriteLine($"  {category.Category}: {Ledger.Money(category.NetSpendingCents)}{delta}");
        }
    }

    private static string Signed(long cents) => (cents > 0 ? "+" : "") + Ledger.Money(cents);

    private static void PrintActivity(ReviewMonth m)
    {
        Console.WriteLine($"{m.Month} | rows: {m.Rows} | active accounts: {m.ActiveAccounts} | transfer rows excluded: {m.ExcludedTransfers}");
        if (m.UnmatchedTransfers > 0) Console.WriteLine($"  Review unmatched transfers: {m.UnmatchedTransfers}");
        if (m.UncategorizedRows > 0) Console.WriteLine($"  Review uncategorized purchases or refunds: {m.UncategorizedRows}");
        if (m.Rows > 0 && m.IncomeCents == 0) Console.WriteLine("  No income recorded. Check for missing deposits.");
    }
}
