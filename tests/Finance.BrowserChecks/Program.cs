using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

// This check never uses the regular preview, its database, or an existing browser profile.
var config = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
var web = Path.GetFullPath("../../../../../src/Finance.Web", AppContext.BaseDirectory);
var assembly = Path.Combine(web, "bin", config, "net10.0", "Finance.Web.dll");
using var listener = new TcpListener(IPAddress.Loopback, 0);
listener.Start();
var port = ((IPEndPoint)listener.LocalEndpoint).Port;
var url = $"https://localhost:{port}";
var temp = Directory.CreateTempSubdirectory("finance-browser-");
var start = new ProcessStartInfo("dotnet")
{
    WorkingDirectory = web, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
    ArgumentList = { assembly, "--environment", "Development", "--Household:Port", port.ToString(),
        "--Household:DataDirectory", temp.FullName, "--Logging:LogLevel:Microsoft.Hosting.Lifetime", "Information" }
};
Process? server = null;
async Task StopAsync()
{
    if (server is null) return;
    if (!server.HasExited)
    {
        server.Kill();
        await server.WaitForExitAsync();
    }
    server.Dispose();
    server = null;
}
async Task StartAsync()
{
    await StopAsync();
    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    server = new Process { StartInfo = start, EnableRaisingEvents = true };
    server.OutputDataReceived += (_, e) =>
    {
        if (e.Data?.Contains($"Now listening on: https://127.0.0.1:{port}") == true) ready.TrySetResult();
    };
    server.Exited += (_, _) => ready.TrySetException(new Exception("Test server exited before startup"));
    server.Start();
    server.BeginOutputReadLine();
    await ready.Task.WaitAsync(TimeSpan.FromSeconds(25));
    if (!File.Exists(Path.Combine(temp.FullName, "access.db"))) throw new Exception("Missing isolated database");
}
listener.Stop();
try
{
    await StartAsync();
    using var driver = await Playwright.CreateAsync();
    await using var chrome = await driver.Chromium.LaunchAsync(new() { Channel = "chrome", Headless = true });
    var first = await chrome.NewPageAsync();
    var second = await chrome.NewPageAsync();
    first.SetDefaultTimeout(7000);
    second.SetDefaultTimeout(7000);
    const string name = "TourOwner";
    const string original = "FictionalOwner123";
    const string updated = "ReplacementTest456";
    static Task Fill(IPage page, string field, string text) =>
        page.Locator($"input[name='{field}']").FillAsync(text);
    static Task Click(IPage page, string text) =>
        page.GetByRole(AriaRole.Button, new() { Name = text, Exact = true }).ClickAsync();

    await first.GotoAsync(url);
    await first.GetByText("Create household", new() { Exact = true }).ClickAsync();
    await Fill(first, "household", "Tour household");
    await Fill(first, "username", name);
    await Fill(first, "password", original);
    await Fill(first, "confirm", original);
    await Click(first, "Create household");
    await first.GetByText("Settings", new() { Exact = true }).ClickAsync();
    await Expect(first.GetByText("Not set up", new() { Exact = true })).ToBeVisibleAsync();
    var form = first.Locator("form[action='/account/recovery-code']");
    first.Dialog += async (_, dialog) => await dialog.AcceptAsync();
    await form.Locator("[name=current]").FillAsync(original);
    await Click(first, "Create recovery code");
    var code = await first.Locator(".code-copy code").InnerTextAsync();
    if (code.Length != 32) throw new Exception("Unexpected code length");
    await HouseholdTour.CheckCopyAsync(first, code);
    await first.ReloadAsync();
    await Expect(first.GetByText("Code no longer visible")).ToBeVisibleAsync();
    await Expect(first.GetByText("Active", new() { Exact = true })).ToBeVisibleAsync();
    await Expect(first.GetByText("Replace recovery code")).ToBeVisibleAsync();
    if ((await first.ContentAsync()).Contains(code)) throw new Exception("Code still present on reload");
    Console.WriteLine("PASS: owner setup, recovery confirmation, copy handler and single display");

    async Task Reset(string value)
    {
        await Fill(second, "username", name);
        await Fill(second, "code", value);
        await Fill(second, "password", updated);
        await Fill(second, "confirm", updated);
        await Click(second, "Reset password");
    }
    await second.GotoAsync(url);
    await second.GetByText("Forgot password?").ClickAsync();
    await Reset((code[0] == 'A' ? "B" : "A") + code[1..]);
    await Expect(second.GetByRole(AriaRole.Alert)).ToContainTextAsync("Check your username");
    await Reset(code);
    await Expect(second.GetByRole(AriaRole.Status)).ToContainTextAsync("Password reset");
    await first.ReloadAsync();
    await Expect(first.GetByText("Welcome back")).ToBeVisibleAsync();
    await second.GetByText("Forgot password?").ClickAsync();
    await Reset(code);
    await Expect(second.GetByRole(AriaRole.Alert)).ToContainTextAsync("Check your username");
    Console.WriteLine("PASS: incorrect code, successful reset, session revocation and blocked reuse");

    async Task Login(string password)
    {
        await Fill(first, "username", name);
        await Fill(first, "password", password);
        await Click(first, "Sign in");
    }
    await Login(original);
    await Expect(first.GetByRole(AriaRole.Alert)).ToContainTextAsync("Sign-in failed");
    await Login(updated);
    await Expect(first.Locator(".identity")).ToContainTextAsync("Tour household");
    await Expect(first.Locator(".aside .badge")).ToHaveTextAsync("Owner");
    await first.GetByText("Settings", new() { Exact = true }).ClickAsync();
    await Expect(first.GetByText("Not set up", new() { Exact = true })).ToBeVisibleAsync();
    Console.WriteLine("PASS: old password rejected, new password accepted, owner role and household preserved");

    var tour = new HouseholdTour(first, second, url, name);
    await tour.ChangePasswordAsync(updated);
    await tour.InviteAsync();
    await tour.OwnershipAsync();
    await tour.SharedActivityAsync();
    await tour.RejoinAsync();
    await tour.SaveLedgerAsync();
    await StartAsync();
    await tour.AfterRestartAsync();
}
finally
{
    await StopAsync();
    // Windows can hold a SQLite file handle briefly after the server exits.
    for (var attempt = 0; ; attempt++)
    {
        try
        {
            temp.Delete(recursive: true);
            break;
        }
        catch (IOException) when (attempt < 20) { await Task.Delay(150); }
    }
}
