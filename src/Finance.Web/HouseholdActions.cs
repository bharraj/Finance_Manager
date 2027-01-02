using Finance.Household;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Finance.Web;

internal static class HouseholdActions
{
    public static async Task<IResult> Handle(Guid homeId, string action, HttpContext context,
        AccessDb db, UserManager<Person> users, SampleHouseholds samples, SignInManager<Person> signIn,
        CodeDisplay display)
    {
        var form = await context.Request.ReadFormAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        // Cookie validation may have tracked the account before this transaction began.
        db.ChangeTracker.Clear();
        var id = users.GetUserId(context.User);
        var user = await db.Users.SingleOrDefaultAsync(x => x.Id == id);
        if (user?.HomeId != homeId || !user.CanEdit) return Results.StatusCode(403);
        if (action is "role" or "invite" or "remove" or "cancel")
        {
            if (user.Access != Access.Owner) return Results.StatusCode(403);
            var result = await Accounts.Manage(action, user, form, db, users, signIn, display);
            if (result is Microsoft.AspNetCore.Http.HttpResults.RedirectHttpResult)
                await transaction.CommitAsync();
            return result;
        }
        if (action == "reset")
        {
            if (user.Access != Access.Owner) return Results.StatusCode(403);
            samples.Reset(homeId);
            return Results.LocalRedirect("/?saved=reset");
        }
        var persistent = action is "ledger-entry" or "ledger-budget";
        var budget = action is "budget" or "ledger-budget";
        if (!budget && action is not ("entry" or "ledger-entry")) return Results.NotFound();
        var index = 0;
        DateOnly start;
        if (persistent)
        {
            if (!SharedLedger.TryMonth(form["month"].ToString(), out start)) return Results.BadRequest();
        }
        else
        {
            if (!int.TryParse(form["month"], out index) || index is < 0 or > 2) return Results.BadRequest();
            start = new DateOnly(2026, index + 9, 1);
        }

        if (!Guid.TryParseExact(form["submission"], "N", out var submission) || submission == Guid.Empty ||
            !decimal.TryParse(form["amount"], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ||
            amount is < 0 or > 999999.99m || decimal.Round(amount, 2) != amount ||
            form.ContainsKey("member") || form.ContainsKey("person"))
            return Results.BadRequest();

        var cents = (long)(amount * 100);
        var kind = budget ? LedgerKind.Budget : form["kind"].ToString() switch
        {
            "Contribution" => LedgerKind.Contribution, "Expense" => LedgerKind.Expense, _ => (LedgerKind?)null
        };
        var date = start;
        if (kind is null || (!budget && (cents == 0 ||
            !DateOnly.TryParseExact(form["date"], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out date) || date.Year != start.Year || date.Month != start.Month)))
            return Results.BadRequest();

        Category? category = null;
        if (kind != LedgerKind.Contribution)
        {
            if (!Enum.TryParse<Category>(form["category"], out var parsed) || !Enum.IsDefined(parsed))
                return Results.BadRequest();
            category = parsed;
        }
        if (persistent)
        {
            var result = await SharedLedger.SaveAsync(db, user, submission, start, kind.Value, date, category, cents, form);
            await transaction.CommitAsync();
            return result;
        }

        var changed = samples.Change(homeId, user.Id, submission, index, month =>
        {
            if (budget) month.SetLimit(category!.Value, cents);
            else month.Add(new Entry(date, cents, new Member(user.UserName!), category));
        });
        var saved = changed ? action : "duplicate";
        var view = budget ? "view=Budgets&" : "";
        return Results.LocalRedirect($"/?{view}month={index}&saved={saved}");
    }
}
