using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Finance.Web;

internal static class Accounts
{
    public static async Task<IResult> Handle(string action, HttpContext context, AccessDb db,
        UserManager<Person> users, SignInManager<Person> signIn, CodeDisplay display)
    {
        var form = await context.Request.ReadFormAsync();
        var signedIn = await users.GetUserAsync(context.User);
        if (action == "logout")
        {
            await signIn.SignOutAsync();
            return Results.LocalRedirect("/");
        }
        if (action is "password" or "recovery-code" or "recover")
            return await AccountSecurity.Handle(action, form, signedIn, users, signIn, display, db);
        if (signedIn is not null && (signedIn.HomeId != null || action != "join"))
            return Results.StatusCode(403);

        var name = form["username"].ToString().Trim();
        var password = form["password"].ToString();
        if (action == "login")
        {
            var result = await signIn.PasswordSignInAsync(name, password, isPersistent: false, lockoutOnFailure: true);
            return Results.LocalRedirect(result.Succeeded ? "/" : "/?error=login");
        }
        if (action is not ("create" or "join")) return Results.NotFound();
        var page = action == "join" ? "/join" : "/create";
        if (signedIn is null && (name.Length is < 3 or > 32 || password.Length is < 12 or > 128))
            return Results.LocalRedirect(page + "?error=account");
        if (signedIn is null && password != form["confirm"].ToString())
            return Results.LocalRedirect(page + "?error=confirm");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var person = signedIn ?? new Person { UserName = name };
        if (action == "join")
        {
            var invite = await db.Invitations.FindAsync(Codes.Hash(form["code"].ToString()));
            if (invite is null || invite.ExpiresUtc <= DateTime.UtcNow || invite.Access is not (Access.Viewer or Access.Editor))
                return Results.LocalRedirect("/join?error=invite");
            person.HomeId = invite.HomeId;
            person.Access = invite.Access;
            db.Invitations.Remove(invite);
        }
        else
        {
            var title = form["household"].ToString().Trim();
            if (title.Length is < 1 or > 50) return Results.LocalRedirect("/create?error=name");
            person.Home = new Home { Name = title };
            person.HomeId = person.Home.Id;
            person.Access = Access.Owner;
        }
        db.Record(person, action == "create" ? "Created the household" : $"Joined as {person.Access}");
        var saved = signedIn is null ? await users.CreateAsync(person, password) : await users.UpdateAsync(person);
        if (!saved.Succeeded) return Results.LocalRedirect(page + "?error=account");
        await transaction.CommitAsync();
        await signIn.SignInAsync(person, isPersistent: false);
        return Results.LocalRedirect("/");
    }

    public static async Task<IResult> Manage(string action, Person actor, IFormCollection form, AccessDb db,
        UserManager<Person> users, SignInManager<Person> signIn, CodeDisplay display)
    {
        var homeId = actor.HomeId!.Value;
        var role = form["access"].ToString() switch
        {
            "Viewer" => Access.Viewer, "Editor" => Access.Editor, "Owner" => Access.Owner, _ => (Access?)null
        };
        var redirect = "/members?saved=" + action;
        switch (action)
        {
            case "invite" when role is Access.Viewer or Access.Editor:
                var code = Codes.New();
                db.Invitations.Add(new Invitation { Id = Codes.Hash(code), HomeId = homeId, Access = role.Value });
                db.Record(actor, $"Created invitation for {role} access");
                redirect = "/members?issued=" + display.Put(actor, "invite", code);
                break;
            case "cancel":
                var invite = await db.Invitations.FindAsync(form["invitation"].ToString());
                if (invite?.HomeId != homeId) return Results.NotFound();
                db.Record(actor, $"Cancelled invitation for {invite.Access} access");
                db.Invitations.Remove(invite);
                break;
            case "remove":
            case "role" when role is not null:
                var target = await users.FindByIdAsync(form["person"].ToString());
                if (target?.HomeId != homeId || target.Id == actor.Id) return Results.StatusCode(403);
                if (action == "role" && target.Access == role) return Results.LocalRedirect("/members");
                if (target.Access == Access.Owner &&
                    !await db.Users.AnyAsync(p => p.HomeId == homeId && p.Id != target.Id && p.Access == Access.Owner))
                    return Results.Conflict();
                if (target.Access == Access.Owner || role == Access.Owner)
                {
                    var check = await signIn.CheckPasswordSignInAsync(actor, form["current"].ToString(), true);
                    if (!check.Succeeded) return Results.LocalRedirect("/members?error=password");
                }
                if (action == "remove")
                {
                    db.Record(actor, $"Removed {target.UserName} ({target.Access})");
                    target.HomeId = null;
                    target.Access = Access.Viewer;
                    if (!(await users.UpdateSecurityStampAsync(target)).Succeeded) return Results.Conflict();
                }
                else
                {
                    db.Record(actor, $"Changed {target.UserName} from {target.Access} to {role}");
                    target.Access = role!.Value;
                    if (!(await users.UpdateAsync(target)).Succeeded) return Results.Conflict();
                }
                break;
            default:
                return Results.BadRequest();
        }
        await db.SaveChangesAsync();
        return Results.LocalRedirect(redirect);
    }
}
