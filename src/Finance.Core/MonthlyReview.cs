namespace Finance.Core;

// Only the aggregate view leaves the ledger. Account aliases stay internal.
internal sealed record MonthActivity(string Month, MonthlyReport? Report, HashSet<string> Accounts,
    int Rows, int Uncategorized);

public sealed record ReviewMonth(string Month, int Rows, int ActiveAccounts, int ExcludedTransfers,
    int UnmatchedTransfers, int UncategorizedRows, long? IncomeCents, long? NetSpendingCents,
    long? SurplusCents)
{
    internal static ReviewMonth From(MonthActivity m) => new(m.Month, m.Rows, m.Accounts.Count,
        m.Report?.Transfers ?? 0, m.Report?.UnmatchedTransfers ?? 0, m.Uncategorized,
        m.Report?.Income, m.Report?.Spending, m.Report?.Surplus);
}

public sealed record CategoryReview(string Category, long NetSpendingCents, long? ChangeCents);
public sealed record MonthChange(long IncomeCents, long NetSpendingCents, long SurplusCents);
public sealed record SurplusGoal(long TargetCents, long? SurplusMinusTargetCents, string? AssessmentSkipped);

public sealed record MonthlyReview(ReviewMonth Current, ReviewMonth Previous, MonthChange? Change,
    string? ComparisonSkipped, IReadOnlyList<CategoryReview> Categories, SurplusGoal? Goal)
{
    public string Currency => "CAD";
    public string Coverage => "unverified";

    internal static MonthlyReview Create(MonthActivity current, MonthActivity previous, long? target)
    {
        var now = current.Report;
        var prior = previous.Report;
        string? reason = null;
        if (now is null) reason = $"No transactions imported for {current.Month}.";
        else if (prior is null) reason = $"No transactions imported for {previous.Month}.";
        else if (!current.Accounts.SetEquals(previous.Accounts))
            reason = "Different accounts had activity. Check both months for missing statements.";
        else if (current.Rows == now.Transfers || previous.Rows == prior.Transfers)
            reason = "At least one month contains only transfers.";

        MonthChange? change = null;
        var categories = new List<CategoryReview>();
        if (now is not null)
        {
            IEnumerable<string> labels = now.Categories.Keys;
            if (reason is null && prior is not null)
            {
                change = new(checked(now.Income - prior.Income), checked(now.Spending - prior.Spending),
                    checked(now.Surplus - prior.Surplus));
                labels = labels.Union(prior.Categories.Keys, StringComparer.Ordinal);
            }
            foreach (var label in labels)
            {
                var amount = now.Categories.GetValueOrDefault(label);
                long? delta = change is null ? null : checked(amount - prior!.Categories.GetValueOrDefault(label));
                categories.Add(new(label, amount, delta));
            }
        }

        if (target < 0) throw new ArgumentException("Use a nonnegative monthly surplus goal.");
        SurplusGoal? goal = null;
        if (target is long cents)
        {
            var skip = now is null ? "No transactions imported."
                : now.Income == 0 ? "No income recorded. Check for missing deposits."
                : !previous.Accounts.IsSubsetOf(current.Accounts) ? "An account active last month is absent. Check statements."
                : now.UnmatchedTransfers > 0 ? "Check unmatched transfers first."
                : null;
            goal = new(cents, skip is null ? checked(now!.Surplus - cents) : null, skip);
        }
        return new(ReviewMonth.From(current), ReviewMonth.From(previous), change, reason,
            categories.OrderByDescending(c => Math.Abs((decimal)(c.ChangeCents ?? c.NetSpendingCents)))
                .ThenBy(c => c.Category, StringComparer.Ordinal).ToArray(), goal);
    }
}
