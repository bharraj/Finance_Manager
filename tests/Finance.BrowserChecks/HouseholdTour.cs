using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

internal sealed class HouseholdTour(IPage owner, IPage member, string url, string ownerName)
{
    const string OwnerPassword = "UpdatedOwnerTest789";
    const string MemberName = "TourMember";
    const string MemberPassword = "OtherMemberTest123";
    static ILocator Button(IPage page, string name) =>
        page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
    static Task Click(IPage page, string name) => Button(page, name).ClickAsync();
    static Task Nav(IPage page, string name) =>
        page.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Link, new() { Name = name, Exact = true }).ClickAsync();
    static Task CheckRole(IPage page, string role) => Expect(page.Locator(".aside .badge")).ToHaveTextAsync(role);
    static ILocator History(IPage page) => page.Locator("section").Filter(new() { HasText = "Access history" });
    static Task Login(IPage page, string name, string password) =>
        Submit(page, "Sign in", ("username", name), ("password", password));

    static async Task Submit(IPage page, string button, params (string Name, string Value)[] fields)
    {
        var form = page.Locator("form").Filter(new() { Has = Button(page, button) });
        foreach (var field in fields)
            await form.Locator($"input[name='{field.Name}']").FillAsync(field.Value);
        await Click(page, button);
    }

    public static async Task CheckCopyAsync(IPage page, string code)
    {
        // Check what is sent to the browser clipboard without modifying the system clipboard.
        await page.EvaluateAsync("Object.defineProperty(navigator, 'clipboard', {value:{writeText: async value => {window.testCopy = value}}}); void 0");
        await Click(page, "Copy code");
        await Expect(page.GetByText("Copied", new() { Exact = true })).ToBeVisibleAsync();
        if (await page.EvaluateAsync<string>("window.testCopy") != code) throw new Exception("Incorrect copy value");
    }

    public async Task ChangePasswordAsync(string oldPassword)
    {
        // Start with two sessions for the owner. The second will later serve as the new member.
        await member.GotoAsync(url);
        await Login(member, ownerName, oldPassword);
        await CheckRole(member, "Owner");
        await Submit(owner, "Create recovery code", ("current", oldPassword));
        var beforeChange = await owner.Locator(".code-copy code").InnerTextAsync();
        var current = owner.Locator("form[action='/account/password'] .password-field").First;
        await current.GetByRole(AriaRole.Button).ClickAsync();
        await Expect(current.Locator("input")).ToHaveAttributeAsync("type", "text");
        await current.GetByRole(AriaRole.Button).ClickAsync();
        await Expect(current.Locator("input")).ToHaveAttributeAsync("type", "password");

        Task Change(string password, string confirm) => Submit(owner, "Change password",
            ("current", password), ("password", OwnerPassword), ("confirm", confirm));
        await Change(oldPassword, oldPassword);
        await Expect(owner.GetByRole(AriaRole.Alert)).ToContainTextAsync("match");
        await Change(MemberPassword, OwnerPassword);
        await Expect(owner.GetByRole(AriaRole.Alert)).ToContainTextAsync("current password");
        await member.ReloadAsync();
        await CheckRole(member, "Owner");
        await Change(oldPassword, OwnerPassword);
        await Expect(owner.GetByRole(AriaRole.Status)).ToContainTextAsync("Password updated");
        await Expect(Button(owner, "Create recovery code")).ToBeVisibleAsync();
        await member.ReloadAsync();
        await Expect(member.GetByText("Welcome back")).ToBeVisibleAsync();
        await Login(member, ownerName, oldPassword);
        await Expect(member.GetByRole(AriaRole.Alert)).ToContainTextAsync("Sign-in failed");
        await member.GetByText("Forgot password?").ClickAsync();
        await Submit(member, "Reset password", ("username", ownerName), ("code", beforeChange),
            ("password", oldPassword), ("confirm", oldPassword));
        await Expect(member.GetByRole(AriaRole.Alert)).ToContainTextAsync("Check your username");
        await member.GetByText("Back to sign in").ClickAsync();
        await Login(member, ownerName, OwnerPassword);
        await CheckRole(member, "Owner");
        await Click(member, "Sign out");
        await owner.GetByText("Back to household").ClickAsync();
        await CheckRole(owner, "Owner");
        Console.WriteLine("PASS: password validation, change, previous code invalidation and other-session sign-out");
    }

    static async Task<string> IssueAsync(IPage page, string role)
    {
        var roles = page.Locator("select[name=access]");
        await Expect(roles.Locator("option")).ToHaveCountAsync(2);
        await roles.SelectOptionAsync(role);
        await Click(page, "Create code");
        var code = await page.Locator(".code-copy code").InnerTextAsync();
        await CheckCopyAsync(page, code);
        await page.ReloadAsync();
        await Expect(page.GetByText("Code no longer visible")).ToBeVisibleAsync();
        if ((await page.ContentAsync()).Contains(code)) throw new Exception("Invitation still visible after refresh");
        return code;
    }

    public async Task InviteAsync()
    {
        await Nav(owner, "Members");
        await Expect(owner.Locator("details.ownership")).ToHaveCountAsync(0);
        var cancelled = await IssueAsync(owner, "Editor");
        await Click(owner, "Cancel code");
        await Expect(History(owner)).ToContainTextAsync("Cancelled invitation for Editor access");
        await member.GetByText("Join with a code").ClickAsync();
        Task Join(string code) => Submit(member, "Join household", ("code", code), ("username", MemberName),
            ("password", MemberPassword), ("confirm", MemberPassword));
        await Join(cancelled);
        await Expect(member.GetByRole(AriaRole.Alert)).ToContainTextAsync("invalid");
        var invite = await IssueAsync(owner, "Viewer");
        await Join(invite);
        await CheckRole(member, "Viewer");
        await Expect(Button(member, "Add entry")).ToHaveCountAsync(0);
        await Nav(member, "Members");
        await Expect(History(member)).ToHaveCountAsync(0);
        await Expect(Button(member, "Create code")).ToHaveCountAsync(0);
        await owner.ReloadAsync();
        await Expect(Button(owner, "Cancel code")).ToHaveCountAsync(0);
        await Expect(History(owner)).ToContainTextAsync("TourMember · Joined as Viewer");
        await Click(member, "Sign out");
        await member.GetByText("Join with a code").ClickAsync();
        await Submit(member, "Join household", ("code", invite), ("username", "UnusedAccount"),
            ("password", MemberPassword), ("confirm", MemberPassword));
        await Expect(member.GetByRole(AriaRole.Alert)).ToContainTextAsync("invalid");
        await member.GetByText("Back to sign in").ClickAsync();
        await Login(member, MemberName, MemberPassword);
        await Nav(member, "Members");
        Console.WriteLine("PASS: one-time invitations, cancellation, blocked reuse and viewer restrictions");
    }

    public async Task OwnershipAsync()
    {
        await owner.GetByText("Make co-owner", new() { Exact = true }).ClickAsync();
        await Submit(owner, "Confirm co-owner", ("current", MemberPassword));
        await Expect(owner.Locator(".warning")).ToContainTextAsync("current password");
        await Expect(History(owner)).Not.ToContainTextAsync("Viewer to Owner");
        await member.ReloadAsync();
        await CheckRole(member, "Viewer");
        await owner.GetByText("Make co-owner", new() { Exact = true }).ClickAsync();
        await Submit(owner, "Confirm co-owner", ("current", OwnerPassword));
        await member.ReloadAsync();
        await CheckRole(member, "Owner");
        await Expect(History(member)).ToContainTextAsync($"{ownerName} · Changed {MemberName} from Viewer to Owner");
        await Expect(member.Locator("details.ownership")).ToHaveCountAsync(1);
        await IssueAsync(member, "Editor");
        await owner.ReloadAsync();
        await Expect(History(owner)).ToContainTextAsync($"{MemberName} · Created invitation for Editor access");
        await Click(owner, "Cancel code");
        await owner.GetByText("Manage owner").ClickAsync();
        await Submit(owner, "Make editor", ("current", OwnerPassword));
        await member.ReloadAsync();
        await CheckRole(member, "Editor");
        await Expect(History(member)).ToHaveCountAsync(0);
        await Expect(Button(member, "Create code")).ToHaveCountAsync(0);
        await Expect(History(owner)).ToContainTextAsync("Changed TourMember from Owner to Editor");
        Console.WriteLine("PASS: owner password confirmation, promotion, shared administration, demotion and owner-only history");
    }

    public async Task SharedActivityAsync()
    {
        await Nav(member, "Overview");
        await Expect(member.Locator("#entry input[name=amount]")).ToHaveValueAsync("25");
        static async Task Preview(IPage page, string amount)
        {
            await Click(page, "Add entry");
            await page.Locator("#entry input[name=amount]").FillAsync(amount);
            await Click(page, "Preview entry");
            await Expect(page.Locator("#entry .preview")).ToContainTextAsync(MemberName);
            await Expect(page.Locator("[data-value=amount]")).ToHaveTextAsync(amount);
        }

        await Preview(member, "100");
        await Click(member, "Confirm entry");
        await Expect(member.Locator(".balance")).ToContainTextAsync("1,530.40");
        await Nav(member, "Budgets");
        await Click(member, "Edit Groceries budget");
        await member.Locator("#limit-Groceries input[name=amount]").FillAsync("800");
        await Click(member, "Save budget");
        await Expect(member.Locator(".budget.Groceries")).ToContainTextAsync("$800");
        await Nav(member, "Overview");
        await Preview(member, "500");
        await Click(owner, "Make viewer");
        await Expect(History(owner)).ToContainTextAsync("Changed TourMember from Editor to Viewer");
        var denied = await member.RunAndWaitForResponseAsync(() => Click(member, "Confirm entry"),
            response => response.Request.Method == "POST" && response.Url.EndsWith("/entry"));
        if (denied.Status != 403) throw new Exception($"Expected 403, received {denied.Status}");
        await Expect(member.Locator("h1")).ToHaveTextAsync("Access unavailable");
        await Expect(member.Locator(".problem")).ToContainTextAsync("no changes were saved");
        await member.GetByText("Return to dashboard").ClickAsync();
        await CheckRole(member, "Viewer");
        await Expect(Button(member, "Add entry")).ToHaveCountAsync(0);
        await Nav(owner, "Overview");
        await Expect(owner.Locator(".balance")).ToContainTextAsync("1,530.40");
        await Expect(owner.Locator(".budget.Groceries")).ToContainTextAsync("$800");
        await Nav(owner, "Activity");
        await Expect(owner.Locator(".activity").Filter(new() { HasText = MemberName })).ToHaveCountAsync(1);
        await Expect(owner.Locator(".activity").Filter(new() { HasText = MemberName })).ToContainTextAsync("$100.00");
        Console.WriteLine("PASS: shared expense and budget, stale $500 submission rejected with a friendly 403 and unchanged totals");
    }

    public async Task RejoinAsync()
    {
        await Nav(owner, "Members");
        await Click(owner, "Remove");
        await Expect(History(owner)).ToContainTextAsync("Removed TourMember (Viewer)");
        await member.ReloadAsync();
        await Expect(member.GetByText("Welcome back")).ToBeVisibleAsync();
        await Login(member, MemberName, MemberPassword);
        await Expect(member.Locator(".authcard")).ToContainTextAsync("no household");
        var invite = await IssueAsync(owner, "Viewer");
        await Submit(member, "Join household", ("code", invite));
        await CheckRole(member, "Viewer");
        await Expect(member.Locator(".balance")).ToContainTextAsync("1,530.40");
        await Expect(member.Locator(".budget.Groceries")).ToContainTextAsync("$800");
        await owner.ReloadAsync();
        await Expect(owner.Locator(".members").First.Locator(".member-row")).ToHaveCountAsync(2);
        await Expect(History(owner).Locator(".member-row").First).ToContainTextAsync("TourMember · Joined as Viewer");
        Console.WriteLine("PASS: removal, revoked session, rejoin as Viewer, retained activity and one membership");
    }

    private string ledgerUrl = "";
    private string submission = "";
    private string entryDate = "";

    public async Task SaveLedgerAsync()
    {
        await owner.GetByRole(AriaRole.Link, new() { Name = "Saved ledger" }).ClickAsync();
        await Expect(owner.GetByText("No entries yet.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Button(owner, "Reset sample activity")).ToHaveCountAsync(0);
        await Click(owner, "Add entry");
        var form = owner.Locator("#entry");
        var amount = form.Locator("input[name=amount]");
        await Expect(amount).ToHaveValueAsync("");
        await Click(owner, "Preview entry");
        await Expect(form.Locator(".preview")).ToBeHiddenAsync();
        await Expect(amount).ToBeFocusedAsync();
        await form.Locator("select[name=kind]").SelectOptionAsync("Contribution");
        await amount.FillAsync("300.50");
        await Click(owner, "Preview entry");
        await Expect(form.Locator(".preview")).ToContainTextAsync("saved ledger entry");
        await Click(owner, "Confirm entry");
        await Expect(owner.Locator(".balance")).ToContainTextAsync("$300.50");
        await Click(owner, "Add entry");
        await Expect(amount).ToHaveValueAsync("");
        submission = await form.Locator("input[name=submission]").InputValueAsync();
        entryDate = await form.Locator("input[name=date]").InputValueAsync();
        ledgerUrl = url + "/ledger?month=" + entryDate[..7];
        await form.Locator("input[name=amount]").FillAsync("75.25");
        await Click(owner, "Preview entry");
        await Click(owner, "Confirm entry");
        await Expect(owner.Locator(".balance")).ToContainTextAsync("$225.25");
        await Nav(owner, "Budgets");
        await Click(owner, "Edit Groceries budget");
        await owner.Locator("#limit-Groceries input[name=amount]").FillAsync("250");
        await Click(owner, "Save budget");
        await member.GotoAsync(ledgerUrl);
        await Expect(member.Locator(".balance")).ToContainTextAsync("$225.25");
        await Expect(member.Locator(".budget.Groceries")).ToContainTextAsync("$250");
        await Expect(Button(member, "Add entry")).ToHaveCountAsync(0);
        await member.GetByRole(AriaRole.Link, new() { Name = "Previous month" }).ClickAsync();
        await Expect(member.Locator(".balance")).ToContainTextAsync("$0.00");
        await owner.GetByRole(AriaRole.Link, new() { Name = "Sample activity" }).ClickAsync();
        await Expect(owner.Locator(".balance")).ToContainTextAsync("1,530.40");
        Console.WriteLine("PASS: saved ledger starts empty, shares entries and budgets, and leaves the sample untouched");
    }

    private async Task VerifyLedgerAsync()
    {
        await owner.GotoAsync(ledgerUrl);
        await Expect(owner.Locator(".balance")).ToContainTextAsync("$225.25");
        await Expect(owner.Locator(".budget.Groceries")).ToContainTextAsync("$250");
        await Click(owner, "Add entry");
        var form = owner.Locator("#entry");
        // Simulate retrying the prior purchase after the server restarted.
        await form.Locator("input[name=submission]").EvaluateAsync("(el, value) => el.value = value", submission);
        await form.Locator("input[name=date]").FillAsync(entryDate);
        await form.Locator("input[name=amount]").FillAsync("75.25");
        await Click(owner, "Preview entry");
        await Click(owner, "Confirm entry");
        await Expect(owner.GetByRole(AriaRole.Status)).ToContainTextAsync("already processed");
        await Expect(owner.Locator(".balance")).ToContainTextAsync("$225.25");
        await Nav(owner, "Activity");
        await Expect(owner.Locator(".activity")).ToHaveCountAsync(2);
        await Nav(owner, "Members");
        await Nav(member, "Members");
        Console.WriteLine("PASS: saved purchases, budgets and duplicate protection survive restart");
    }

    public async Task AfterRestartAsync()
    {
        // Sign back in to verify stored roles even if the browser still has an active session.
        await owner.GotoAsync(url);
        await member.GotoAsync(url);
        await Click(owner, "Sign out");
        await Click(member, "Sign out");
        await Login(owner, ownerName, OwnerPassword);
        await Login(member, MemberName, MemberPassword);
        await CheckRole(owner, "Owner");
        await CheckRole(member, "Viewer");
        await Expect(member.Locator(".balance")).ToContainTextAsync("1,630.40");
        await Nav(owner, "Members");
        await Expect(History(owner)).ToContainTextAsync("Changed TourMember from Owner to Editor");
        await Expect(History(owner)).ToContainTextAsync("Removed TourMember (Viewer)");
        await Expect(History(owner).Locator(".member-row").First).ToContainTextAsync("TourMember · Joined as Viewer");
        await Nav(member, "Members");
        await Expect(History(member)).ToHaveCountAsync(0);
        Console.WriteLine("PASS: accounts, Viewer role and access history survive server restart while sample finances reset");

        await VerifyLedgerAsync();

        // Repeat with Editor to check that rejoining uses the new invitation's role, not the prior role.
        await Click(owner, "Remove");
        await member.ReloadAsync();
        await member.GotoAsync(url);
        await Login(member, MemberName, MemberPassword);
        var editorInvite = await IssueAsync(owner, "Editor");
        await Submit(member, "Join household", ("code", editorInvite));
        await CheckRole(member, "Editor");
        await Expect(Button(member, "Add entry")).ToBeVisibleAsync();
        await owner.ReloadAsync();
        await Expect(History(owner).Locator(".member-row").First).ToContainTextAsync("TourMember · Joined as Editor");
        Console.WriteLine("PASS: rejoining with an Editor invitation assigns the new role");
    }
}
