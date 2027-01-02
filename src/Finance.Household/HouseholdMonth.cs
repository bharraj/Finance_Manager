namespace Finance.Household;

// An expense uses the shared pool. A contribution funds it. Neither represents personal income.
public enum Category { Housing, Groceries, Utilities, Transport, Leisure }
public sealed record Member(string Name)
{
    public static readonly Member Alex = new("Alex (sample)");
    public static readonly Member Sam = new("Sam (sample)");
    public override string ToString() => Name;
}
public sealed record Entry(DateOnly Date, long Cents, Member Member, Category? Category)
{
    public bool IsContribution => Category is null;
}

public sealed class HouseholdMonth
{
    private readonly List<Entry> entries = [];
    private readonly Dictionary<Category, long> limits = new();
    public DateOnly Start { get; }
    public DateOnly End => Start.AddMonths(1).AddDays(-1);
    public IEnumerable<Entry> Entries => entries.AsEnumerable().Reverse().OrderByDescending(e => e.Date);
    public long Contributions => entries.Where(e => e.IsContribution).Sum(e => e.Cents);
    public long Expenses => entries.Where(e => !e.IsContribution).Sum(e => e.Cents);
    public long Remaining => checked(Contributions - Expenses);
    public long Budget => limits.Values.Sum();
    public long Spent(Category category) => entries.Where(e => e.Category == category).Sum(e => e.Cents);
    public long Limit(Category category) => limits.GetValueOrDefault(category);
    public long Contributed(Member member) => entries.Where(e => e.IsContribution && e.Member == member).Sum(e => e.Cents);

    public HouseholdMonth(DateOnly date) => Start = new(date.Year, date.Month, 1);

    public void Add(Entry entry)
    {
        if (entry.Date < Start || entry.Date > End || entry.Cents <= 0 ||
            string.IsNullOrWhiteSpace(entry.Member?.Name) || (entry.Category is { } category && !Enum.IsDefined(category)))
            throw new ArgumentException("Choose a valid member, category, positive amount and date in this month.");
        entries.Add(entry);
    }

    public void SetLimit(Category category, long cents)
    {
        if (cents < 0 || !Enum.IsDefined(category)) throw new ArgumentOutOfRangeException(nameof(cents));
        limits[category] = cents;
    }

    public HouseholdMonth Snapshot()
    {
        var copy = new HouseholdMonth(Start);
        copy.entries.AddRange(entries);
        foreach (var pair in limits) copy.SetLimit(pair.Key, pair.Value);
        return copy;
    }
}
