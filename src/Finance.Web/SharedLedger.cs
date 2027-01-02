using System.Globalization;
using Finance.Household;
using Microsoft.EntityFrameworkCore;

namespace Finance.Web;

internal static class SharedLedger
{
    public static bool TryMonth(string value, out DateOnly start) =>
        DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out start) && start.Year < 9999;

    public static string Period(DateOnly date) => date.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static async Task<(HouseholdMonth Month, Dictionary<Category, long> Versions)> ReadAsync(
        AccessDb db, Guid homeId, DateOnly start)
    {
        var month = new HouseholdMonth(start);
        var versions = new Dictionary<Category, long>();
        var rows = await db.Ledger.AsNoTracking()
            .Where(r => r.HomeId == homeId && r.Date >= month.Start && r.Date <= month.End)
            .OrderBy(r => r.Id).ToListAsync();
        foreach (var row in rows)
        {
            if (row.Kind == LedgerKind.Budget)
            {
                var category = row.Category!.Value;
                month.SetLimit(category, row.Cents);
                versions[category] = row.Id;
            }
            else
                month.Add(new Entry(row.Date, row.Cents, new Member(row.RecordedBy), row.Category));
        }
        return (month, versions);
    }

    // Called inside the same SQLite write transaction as the membership check.
    public static async Task<IResult> SaveAsync(AccessDb db, Person author, Guid submission, DateOnly start,
        LedgerKind kind, DateOnly date, Category? category, long cents, IFormCollection form)
    {
        var homeId = author.HomeId!.Value;
        var budget = kind == LedgerKind.Budget;
        var page = $"/ledger?month={Period(start)}" + (budget ? "&view=Budgets" : "");
        var prior = await db.Ledger.AsNoTracking().SingleOrDefaultAsync(r => r.HomeId == homeId &&
            r.AuthorId == author.Id && r.SubmissionId == submission);
        if (prior is not null)
        {
            if (prior.Kind != kind || prior.Date != date || prior.Category != category || prior.Cents != cents)
                return Results.Conflict();
            return Results.LocalRedirect(page + "&saved=duplicate");
        }
        if (budget)
        {
            if (!long.TryParse(form["version"], out var submittedVersion)) return Results.BadRequest();
            var current = await db.Ledger.Where(r => r.HomeId == homeId && r.Kind == LedgerKind.Budget &&
                r.Date == start && r.Category == category).MaxAsync(r => (long?)r.Id) ?? 0;
            if (current != submittedVersion) return Results.Conflict();
        }
        db.Ledger.Add(new LedgerRecord
        {
            HomeId = homeId, AuthorId = author.Id, RecordedBy = author.UserName!, SubmissionId = submission,
            Date = date, Kind = kind, Cents = cents, Category = category
        });
        await db.SaveChangesAsync();
        return Results.LocalRedirect(page + (budget ? "&saved=budget" : "&saved=entry"));
    }
}
