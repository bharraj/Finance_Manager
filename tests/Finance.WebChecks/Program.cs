using System.Net;
using System.Text.RegularExpressions;
using Finance.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

var directory = Directory.CreateTempSubdirectory("finance-web-checks-");
Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_FINANCE_WEB",
    Path.GetFullPath("../../../../../src/Finance.Web", AppContext.BaseDirectory));
Environment.SetEnvironmentVariable("Household__DataDirectory", directory.FullName);
Environment.SetEnvironmentVariable("Logging__LogLevel__Default", "Warning");
const string password = "FictionalAccess1234";
try
{
    UpgradeChecks.Run(directory.FullName);
    using var app = new WebApplicationFactory<AccessDb>();
    HttpClient Client() => app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
    using var owner = Client();
    using var guest = Client();
    using var outsider = Client();
    using var anon = Client();
    static void Check(bool valid, string why)
    {
        if (!valid) throw new InvalidOperationException(why);
    }
    static string Match(string html, string pattern)
    {
        var match = Regex.Match(html, pattern);
        Check(match.Success, $"Missing expected markup for {pattern}");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
    static async Task<string> Post(HttpClient client, string path, Dictionary<string,string> fields,
        int expected = 302, string? page = null)
    {
        page ??= await client.GetStringAsync("/");
        fields["__RequestVerificationToken"] = Match(page, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"");
        var response = await client.PostAsync(path, new FormUrlEncodedContent(fields));
        Check((int)response.StatusCode == expected, $"{path} returned {response.StatusCode}, expected {expected}");
        if (expected == 403) Check((await response.Content.ReadAsStringAsync()).Contains("Return to dashboard"), "No recovery link");
        return response.Headers.Location?.ToString() ?? "";
    }

    static Dictionary<string,string> NewAccount(string name) => new() {
        ["username"] = name, ["password"] = password, ["confirm"] = password, ["household"] = name + " House" };
    static Dictionary<string,string> Expense() => new() {
        ["submission"] = Guid.NewGuid().ToString("N"),
        ["amount"] = "25.00", ["category"] = "Groceries", ["kind"] = "Expense", ["date"] = "2026-11-30", ["month"] = "2" };

    Check(!(await anon.GetStringAsync("/")).Contains("1,630.40"), "Unauthenticated activity disclosure");
    Check((await anon.GetAsync("/members")).StatusCode == HttpStatusCode.Forbidden, "Members page accessible");
    Check((await anon.PostAsync("/account/create", new FormUrlEncodedContent(NewAccount("NoToken")))).StatusCode ==
        HttpStatusCode.BadRequest, "Missing antiforgery token accepted");
    Check(await Post(owner, "/account/create", NewAccount("Maple")) == "/", "Owner creation failed");
    var ownerPage = await owner.GetStringAsync("/members");
    var home = Match(ownerPage, "action=\"/h/([^/]+)/invite\"");
    var prefix = "/h/" + home + "/";
    await Post(anon, prefix + "entry", Expense(), 403);
    await Post(owner, prefix + "invite", new() { ["access"] = "Owner" }, 400);
    Console.WriteLine("PASS: private by default, antiforgery, owner creation, no owner invitations");

    async Task<string> Invite()
    {
        var receipt = await Post(owner, prefix + "invite", new() { ["access"] = "Viewer" });
        var value = Match(await owner.GetStringAsync(receipt), "<code>([A-F0-9]+)</code>");
        Check(!(await owner.GetStringAsync(receipt)).Contains(value), "Invitation displayed twice");
        return value;
    }
    async Task<string> Join(HttpClient client, string name, string code)
    {
        var fields = NewAccount(name);
        fields["code"] = code;
        fields["access"] = "Owner";
        return await Post(client, "/account/join", fields);
    }
    var cancelled = await Invite();
    await Post(owner, prefix + "cancel", new() { ["invitation"] = Codes.Hash(cancelled) });
    Check(await Join(guest, "Guest", cancelled) == "/join?error=invite", "Cancelled invitation joined");
    var expired = await Invite();
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AccessDb>();
        Check(db.Database.GetDbConnection().DataSource == Path.Combine(directory.FullName, "access.db"), "Wrong test database");
        await db.Invitations.Where(x => x.Id == Codes.Hash(expired)).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresUtc, DateTime.UnixEpoch));
    }
    Check(await Join(guest, "Guest", expired) == "/join?error=invite", "Expired invitation joined");
    var code = await Invite();
    Check(await Join(guest, "Guest", code) == "/", "Viewer join failed");
    Check(await Join(outsider, "Other", code) == "/join?error=invite", "Invitation reused");
    Console.WriteLine("PASS: cancellation, expiry and one-time invitation redemption");

    var guestPage = await guest.GetStringAsync("/");
    Check(guestPage.Contains("Maple House") && !guestPage.Contains("Add entry"), "Viewer got edit access");
    await Post(guest, prefix + "entry", Expense(), 403);
    await Post(guest, prefix + "budget", Expense(), 403);
    await Post(guest, prefix + "invite", new() { ["access"] = "Editor" }, 403);
    var guestId = Match(await owner.GetStringAsync("/members"), "name=\"person\" value=\"([^\"]+)\"");
    await Post(owner, prefix + "role", new() { ["person"] = guestId, ["access"] = "Editor" });
    var editorPage = await guest.GetStringAsync("/");
    Check(editorPage.Contains("Add entry"), "Role change did not apply to active session");
    var forged = Expense();
    forged["member"] = "Maple";
    await Post(guest, prefix + "entry", forged, 400);
    var form = Expense();
    form["submission"] = Match(editorPage, "name=\"submission\" value=\"([^\"]+)\"");
    var parallel = await Task.WhenAll(Post(guest, prefix + "entry", new(form), page: editorPage),
        Post(guest, prefix + "entry", new(form), page: editorPage));
    Check(parallel.Count(x => x.EndsWith("saved=entry")) == 1 &&
        parallel.Count(x => x.EndsWith("saved=duplicate")) == 1, "Concurrent replay processed twice");
    await Post(guest, prefix + "reset", new(), 403);
    var shared = await owner.GetStringAsync("/");
    Check(shared.Contains("1,605.40") && shared.Contains("Guest") && shared.Contains("530.80"), "Entry not attributed or shared");
    await Post(guest, prefix + "entry", Expense());
    Check((await owner.GetStringAsync("/")).Contains("1,580.40"), "Different identical purchase omitted");
    var budget = Expense();
    await Post(guest, prefix + "budget", new(budget));
    Check((await Post(guest, prefix + "budget", new(budget))).EndsWith("saved=duplicate"), "Budget replayed");
    Console.WriteLine("PASS: concurrent form retries, separate equal purchases and budget replay");
    Console.WriteLine("PASS: view-only restrictions, promotion, attribution and shared totals");

    await Post(outsider, "/account/create", NewAccount("Other"));
    var other = Match(await outsider.GetStringAsync("/members"), "action=\"/h/([^/]+)/invite\"");
    Check((await outsider.GetAsync("/?household=" + home)).StatusCode == HttpStatusCode.Forbidden, "Cross-household view");
    Check(!(await outsider.GetStringAsync("/")).Contains("1,580.40"), "Sample changes leaked");
    await Post(outsider, prefix + "entry", Expense(), 403);
    await Post(outsider, "/h/" + other + "/remove", new() { ["person"] = guestId }, 403);
    // Persistent forms carry a calendar month, never an index into the sample months.
    const string ledgerUrl = "/ledger?month=2026-11";
    var blank = await guest.GetStringAsync(ledgerUrl);
    Check(blank.Contains("No entries yet") && !blank.Contains("Alex (sample)") &&
        !blank.Contains("Reset sample activity"), "Sample data leaked into ledger");
    var savedEntry = Expense();
    savedEntry["month"] = "2026-11";
    savedEntry["submission"] = Match(blank, "name=\"submission\" value=\"([^\"]+)\"");
    var entryPath = prefix + "ledger-entry";
    var budgetPath = prefix + "ledger-budget";
    await Post(outsider, entryPath, new(savedEntry), 403);
    await Post(guest, entryPath, new(savedEntry) { ["date"] = "2026-10-31" }, 400);
    await Post(guest, entryPath, new(savedEntry) { ["amount"] = "25.001" }, 400);
    await Post(guest, prefix + "entry", new(savedEntry), 400);
    await Post(guest, entryPath, Expense(), 400);
    var savedAttempts = await Task.WhenAll(Post(guest, entryPath, new(savedEntry), page: blank),
        Post(guest, entryPath, new(savedEntry), page: blank));
    Check(savedAttempts.Count(x => x.EndsWith("saved=entry")) == 1 &&
        savedAttempts.Count(x => x.EndsWith("saved=duplicate")) == 1, "Duplicate ledger entry recorded");
    await Post(guest, entryPath, new(savedEntry) { ["amount"] = "60" }, 409);
    var secondExpense = new Dictionary<string,string>(savedEntry) { ["submission"] = Guid.NewGuid().ToString("N") };
    await Post(guest, entryPath, secondExpense);
    await Post(owner, entryPath, new(savedEntry) { ["kind"] = "Contribution", ["amount"] = "100.11",
        ["submission"] = Guid.NewGuid().ToString("N") });
    var savedBudget = new Dictionary<string,string>(savedEntry)
    {
        ["amount"] = "400", ["version"] = "0", ["submission"] = Guid.NewGuid().ToString("N")
    };
    await Post(owner, budgetPath, new(savedBudget));
    Check((await Post(owner, budgetPath, new(savedBudget))).EndsWith("saved=duplicate"), "Replayed budget changed ledger");
    await Post(guest, budgetPath, new(savedBudget) { ["amount"] = "800" }, 409);
    var budgetPage = await guest.GetStringAsync(ledgerUrl + "&view=Budgets");
    var version = Match(budgetPage, "id=\"limit-Groceries\"[\\s\\S]+?name=\"version\" value=\"([0-9]+)\"");
    await Post(guest, budgetPath, new(savedBudget) { ["version"] = version, ["amount"] = "800" });
    await Post(owner, prefix + "reset", new());
    var ledgerPage = await owner.GetStringAsync(ledgerUrl);
    Check(ledgerPage.Contains("50.11") && ledgerPage.Contains("800") && ledgerPage.Contains("Guest") &&
        ledgerPage.Contains("100.11"), "Ledger totals, budget revision or attribution lost");
    Check((await outsider.GetStringAsync(ledgerUrl)).Contains("No entries yet") &&
        (await owner.GetStringAsync("/ledger?month=2026-10")).Contains("No entries yet"),
        "Ledger leaked across households or months");
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AccessDb>();
        Check(await db.Ledger.CountAsync() == 5 &&
            await db.Ledger.CountAsync(r => r.AuthorId == guestId && r.Kind == LedgerKind.Expense) == 2,
            "Expected two purchases, one contribution and two budget revisions");
    }
    Console.WriteLine("PASS: saved entries, month and household isolation, concurrent replay and stale budgets");

    await Post(owner, prefix + "role", new() { ["person"] = guestId, ["access"] = "Viewer" });
    await Post(guest, entryPath, new(secondExpense), 403, blank);
    await Post(guest, budgetPath, new(savedBudget), 403, blank);
    await Post(guest, prefix + "entry", Expense(), 403, editorPage);
    await Post(owner, prefix + "remove", new() { ["person"] = guestId });
    var denied = await guest.PostAsync(prefix + "entry", new FormUrlEncodedContent(new Dictionary<string,string> {
        ["__RequestVerificationToken"] = Match(editorPage, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"") }));
    Check(denied.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.BadRequest, "Revoked form accepted");
    Check(!(await guest.GetStringAsync("/")).Contains("Maple House"), "Removed member still has access");
    Console.WriteLine("PASS: household isolation, stale form denial and revocation");
    await Post(guest, "/account/login", NewAccount("Guest"));
    Check(!(await guest.GetStringAsync(ledgerUrl)).Contains("50.11"), "Removed user retained ledger access");
    Check((await owner.GetStringAsync(ledgerUrl)).Contains("Guest"), "Removal erased ledger attribution");
    Check((await guest.GetStringAsync("/")).Contains("no household"), "Removed account still has a household");
    await Post(guest, "/account/join", new() { ["code"] = await Invite() });
    var rejoined = await guest.GetStringAsync("/members");
    Check(rejoined.Contains("Guest") && !rejoined.Contains("Access history"), "Rejoin exposed administration history");
    Check(Match(await owner.GetStringAsync("/members"), "name=\"person\" value=\"([^\"]+)\"") == guestId,
        "New account created during rejoin");
    string ownerId;
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AccessDb>();
        ownerId = (await db.Users.SingleAsync(x => x.UserName == "Maple")).Id;
        Check(await db.Events.CountAsync(e => e.Actor == "Guest" && e.Change == "Joined as Viewer") == 2,
            "Join and rejoin history incomplete");
        Check(!await db.Events.AnyAsync(e => e.Change.Contains(code)), "Invitation in history");
    }
    await Post(owner, prefix + "remove", new() { ["person"] = ownerId }, 403);
    await Post(owner, prefix + "role", new() { ["person"] = ownerId, ["access"] = "Viewer" }, 403);
    var promote = new Dictionary<string,string> { ["person"] = guestId, ["access"] = "Owner" };
    await Post(guest, prefix + "role", new(promote), 403);
    Check((await Post(owner, prefix + "role", new(promote))).EndsWith("error=password"), "Missing password accepted");
    promote["current"] = password;
    await Post(owner, prefix + "role", promote);
    var log = await guest.GetStringAsync("/members");
    Check(log.Contains("Changed Guest from Viewer to Owner") && log.Contains("Removed Guest") &&
        !(await outsider.GetStringAsync("/members")).Contains("Removed Guest"), "Access history incomplete or leaked");
    await Post(guest, prefix + "invite", new() { ["access"] = "Editor" });
    await Post(owner, prefix + "role", new() { ["person"] = guestId, ["access"] = "Viewer", ["current"] = password });
    await Post(guest, prefix + "invite", new() { ["access"] = "Viewer" }, 403);
    Console.WriteLine("PASS: rejoin, history isolation, co-ownership, password confirmation and owner safeguards");

    await Post(owner, "/account/logout", new());
    Check(!(await owner.GetStringAsync("/")).Contains("Maple House"), "Logout failed");
    Check(await Post(owner, "/account/login", NewAccount("Maple")) == "/", "Sign-in failed");
    Check((await owner.GetStringAsync("/")).Contains("Maple House"), "Account lost membership");
    Console.WriteLine("PASS: sign out and sign back in");

    const string replacement = "OnlyInTests2027";
    using var otherLogin = Client();
    await Post(otherLogin, "/account/login", NewAccount("Guest"));
    var change = new Dictionary<string,string> { ["current"] = password, ["password"] = replacement, ["confirm"] = "invalid" };
    Check((await Post(guest, "/account/password", new(change))).EndsWith("error=confirm"), "Mismatched password");
    change["confirm"] = replacement;
    Check((await Post(guest, "/account/password", change)).EndsWith("saved=password"), "Password change failed");
    Check(!(await otherLogin.GetStringAsync("/")).Contains("Maple House"), "Other sign-in survived password change");
    async Task<string> RecoveryCode()
    {
        var receipt = await Post(guest, "/account/recovery-code", new() { ["current"] = replacement });
        var recovery = Match(await guest.GetStringAsync(receipt), "<code>([A-F0-9]+)</code>");
        var refreshed = await guest.GetStringAsync(receipt);
        Check(!refreshed.Contains(recovery) && refreshed.Contains("Code no longer visible") &&
            refreshed.Contains(">Active<") && refreshed.Contains("Replace recovery code"), "Unexpected recovery status on reload");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AccessDb>();
        Check((await db.Users.SingleAsync(p => p.Id == guestId)).RecoveryHash == Codes.Hash(recovery),
            "Recovery hash was not stored for the correct user");
        return recovery;
    }
    Check((await Post(guest, "/account/recovery-code", new() { ["current"] = password })).EndsWith("error=current"),
        "Previous password accepted for recovery setup");
    var oldCode = await RecoveryCode();
    var fresh = await RecoveryCode();
    var reset = NewAccount("Guest");
    reset["code"] = oldCode;
    Check((await Post(anon, "/account/recover", new(reset))).EndsWith("error=recover"), "Replaced code accepted");
    reset["code"] = fresh;
    Check((await Post(anon, "/account/recover", new(reset) { ["username"] = "Maple" })).EndsWith("error=recover"),
        "Recovery code accepted for a different user");
    Check((await Post(anon, "/account/recover", new(reset) { ["confirm"] = "mismatch" })).EndsWith("error=confirm"),
        "Mismatched reset accepted");
    Check((await Post(anon, "/account/recover", new(reset))).EndsWith("saved=recovered"), "Recovery failed");
    Check((await Post(anon, "/account/recover", new(reset))).EndsWith("error=recover"), "Code reused");
    Check(!(await guest.GetStringAsync("/")).Contains("Maple House"), "Previous session survived recovery");
    Check((await Post(guest, "/account/login", new() { ["username"] = "Guest", ["password"] = replacement }))
        .EndsWith("error=login"), "Old password still works after recovery");
    Check(await Post(guest, "/account/login", NewAccount("Guest")) == "/", "Recovered login failed");
    Check((await guest.GetStringAsync("/settings")).Contains("Create recovery code"), "Consumed code still active");
    await Post(guest, prefix + "entry", Expense(), 403);
    Check((await guest.GetStringAsync("/")).Contains("Maple House"), "Recovered account lost membership");
    Console.WriteLine("PASS: password changes, session expiry, recovery code replacement and single use");

    // Two registrations with one code must yield exactly one new member.
    using var applicantA = Client();
    using var applicantB = Client();
    var lastCode = await Invite();
    var attempts = await Task.WhenAll(Join(applicantA, "ApplicantA", lastCode), Join(applicantB, "ApplicantB", lastCode));
    Check(attempts.Count(x => x == "/") == 1 && attempts.Count(x => x == "/join?error=invite") == 1,
        "One invitation was redeemed more than once or no one joined");
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AccessDb>();
        Check(await db.Users.CountAsync(p => p.UserName!.StartsWith("Applicant")) == 1 &&
            await db.Events.CountAsync(e => e.Actor.StartsWith("Applicant")) == 1, "Failed join left partial data");
    }
    Console.WriteLine("PASS: concurrent invitation redemption creates one account and one history event");

    // Cross a history page boundary. The cursor must neither skip nor repeat the oldest visible event.
    for (var i = 0; i < 8; i++)
    {
        var pending = await Invite();
        await Post(owner, prefix + "cancel", new() { ["invitation"] = Codes.Hash(pending) });
    }
    var recent = await owner.GetStringAsync("/members");
    var previous = await owner.GetStringAsync(Match(recent, "href=\"(/members[?]before=[0-9]+)\""));
    Check(Regex.Matches(recent, "<time ").Count == 25 && previous.Contains("Created the household") &&
        !recent.Contains("Created the household") && previous.Contains("Latest changes"), "History page boundary failed");
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AccessDb>();
        var expectedEvents = await db.Events.CountAsync(e => e.HomeId == Guid.Parse(home));
        Check(Regex.Matches(previous, "<time ").Count + 25 == expectedEvents, "Wrong number of history items");
    }
    Check(!(await guest.GetStringAsync("/members?before=10000")).Contains("Access history"), "History exposed on older page");
    Console.WriteLine("PASS: access history pagination and role checks on older events");

    // Both owners have the other owner's role form open before either change is submitted.
    await Post(owner, prefix + "role", new(promote));
    int beforeDemotions;
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AccessDb>();
        beforeDemotions = await db.Events.CountAsync(e => e.HomeId == Guid.Parse(home));
    }
    var bothOwners = await Task.WhenAll(owner.GetStringAsync("/members"), guest.GetStringAsync("/members"));
    Check(bothOwners.All(html => html.Contains("Manage owner")), "Both sessions must start as owners");
    async Task<HttpStatusCode> Demote(HttpClient actor, string page, string target)
    {
        using var response = await actor.PostAsync(prefix + "role", new FormUrlEncodedContent(new Dictionary<string,string>
        {
            ["__RequestVerificationToken"] = Match(page, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\""),
            ["person"] = target, ["access"] = "Viewer", ["current"] = password
        }));
        return response.StatusCode;
    }
    var changes = await Task.WhenAll(Demote(owner, bothOwners[0], guestId), Demote(guest, bothOwners[1], ownerId));
    Check(changes.Count(x => x == HttpStatusCode.Found) == 1 && changes.Count(x => x == HttpStatusCode.Forbidden) == 1,
        "Conflicting co-owner changes did not produce one success and one rejection");
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AccessDb>();
        var homeId = Guid.Parse(home);
        Check(await db.Users.CountAsync(p => p.HomeId == homeId && p.Access == Access.Owner) == 1,
            "Concurrent changes did not leave exactly one owner");
        Check(await db.Events.CountAsync(e => e.HomeId == homeId) == beforeDemotions + 1,
            "Rejected change recorded in history or successful change missing");
    }
    Console.WriteLine("PASS: competing demotions leave one owner and record only the successful change");
}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    directory.Delete(recursive: true);
}
