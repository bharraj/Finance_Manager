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
        if (!Guid.TryParseExact(form["submission"], "N", out var submission) || submission == Guid.Empty ||
            !int.TryParse(form["month"], out var index) || index is < 0 or > 2 ||
            !decimal.TryParse(form["amount"], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ||
            amount is < 0 or > 999999.99m || decimal.Round(amount, 2) != amount)
            return Results.BadRequest();

        var cents = (long)(amount * 100);
        var contribution = action == "entry" && form["kind"] == "Contribution";
        if (!Enum.TryParse<Category>(form["category"], out var category) || !Enum.IsDefined(category))
        {
            if (!contribution) return Results.BadRequest();
        }
        if (action == "budget")
        {
            if (!samples.Change(homeId, user.Id, submission, index, month => month.SetLimit(category, cents)))
                return Results.LocalRedirect($"/?view=Budgets&month={index}&saved=duplicate");
            return Results.LocalRedirect($"/?view=Budgets&month={index}&saved=budget");
        }
        if (action != "entry" || cents == 0 || (!contribution && form["kind"] != "Expense") ||
            form.ContainsKey("member") || form.ContainsKey("person") ||
            !DateOnly.TryParseExact(form["date"], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) || date.Year != 2026 || date.Month != index + 9)
            return Results.BadRequest();

        var entry = new Entry(date, cents, new Member(user.UserName!), contribution ? null : category);
        if (!samples.Change(homeId, user.Id, submission, index, month => month.Add(entry)))
            return Results.LocalRedirect($"/?month={index}&saved=duplicate");
        return Results.LocalRedirect($"/?month={index}&saved=entry");
    }
}
