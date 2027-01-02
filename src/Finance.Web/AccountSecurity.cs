using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;
using System.Text;

namespace Finance.Web;

internal static class AccountSecurity
{
    public static async Task<IResult> Handle(string action, IFormCollection form, Person? person,
        UserManager<Person> users, SignInManager<Person> signIn, CodeDisplay display, AccessDb db)
    {
        var password = form["password"].ToString();
        var recovery = action == "recover";
        if (recovery && person is not null) return Results.StatusCode(403);
        if (action != "recovery-code" &&
            (password.Length is < 12 or > 128 || password != form["confirm"].ToString()))
            return Results.LocalRedirect((recovery ? "/recover" : "/settings") + "?error=confirm");

        if (recovery)
        {
            // Serialize redemption with changing the hash and invalidating all existing sessions.
            await using var tx = await db.Database.BeginTransactionAsync();
            var user = await users.FindByNameAsync(form["username"].ToString().Trim());
            var digest = Codes.Hash(form["code"].ToString());
            if (user?.RecoveryHash is null || !CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(user.RecoveryHash), Encoding.ASCII.GetBytes(digest)))
                return Results.LocalRedirect("/recover?error=recover");
            user.RecoveryHash = null;
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var reset = await users.ResetPasswordAsync(user, token, password);
            if (!reset.Succeeded) return Results.LocalRedirect("/recover?error=policy");
            await tx.CommitAsync();
            return Results.LocalRedirect("/?saved=recovered");
        }

        if (person is null) return Results.StatusCode(403);
        var current = form["current"].ToString();
        var verified = await signIn.CheckPasswordSignInAsync(person, current, lockoutOnFailure: true);
        if (!verified.Succeeded) return Results.LocalRedirect("/settings?error=current");
        if (action == "recovery-code")
        {
            var code = Codes.New();
            person.RecoveryHash = Codes.Hash(code);
            if (!(await users.UpdateAsync(person)).Succeeded) return Results.Conflict();
            return Results.LocalRedirect("/settings?issued=" + display.Put(person, "recovery", code));
        }

        if (current == password) return Results.LocalRedirect("/settings?error=same");
        person.RecoveryHash = null;
        var changed = await users.ChangePasswordAsync(person, current, password);
        if (!changed.Succeeded) return Results.LocalRedirect("/settings?error=policy");
        await signIn.RefreshSignInAsync(person);
        return Results.LocalRedirect("/settings?saved=password");
    }
}
