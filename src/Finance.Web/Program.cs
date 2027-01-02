using Finance.Web;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting.WindowsServices;

var service = WindowsServiceHelpers.IsWindowsService();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // Windows services can start in System32. Read assets and settings beside the published executable.
    ContentRootPath = service ? AppContext.BaseDirectory : null,
    EnvironmentName = service ? Environments.Production : null
});
builder.Services.AddWindowsService(options => options.ServiceName = "FinanceManager");

// The default endpoint is always local. A service can opt into a specific home-network address.
var port = builder.Configuration.GetValue<int>("Household:Port");
if (port is < 1 or > 65535 || builder.Configuration.GetSection("Kestrel:Endpoints").Exists())
    throw new InvalidOperationException("Set Household:Port to a valid port. Additional endpoints are disabled.");
LocalHosting.Configure(builder, service, port);

var root = builder.Configuration["Household:DataDirectory"] ?? Path.Combine(
    Environment.GetFolderPath(service ? Environment.SpecialFolder.CommonApplicationData :
        Environment.SpecialFolder.LocalApplicationData), "FinanceManager",
    service ? "Service" : builder.Environment.EnvironmentName);
Directory.CreateDirectory(root);
var keys = builder.Services.AddDataProtection().SetApplicationName($"FinanceManager-{port}")
    .PersistKeysToFileSystem(Directory.CreateDirectory(Path.Combine(root, "keys")));
if (OperatingSystem.IsWindows()) keys.ProtectKeysWithDpapi();
var connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "access.db") };
builder.Services.AddDbContext<AccessDb>(options => options.UseSqlite(connection.ToString()));
builder.Services.AddIdentity<Person, IdentityRole>(options =>
{
    options.Password.RequiredLength = 12;
    options.Password.RequireNonAlphanumeric = false;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
}).AddEntityFrameworkStores<AccessDb>().AddDefaultTokenProviders();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<CodeDisplay>();
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = $"__Host-Finance-{port}";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
});
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = $"__Host-Finance-CSRF-{port}";
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});
builder.Services.AddSingleton<SampleHouseholds>();
builder.Services.AddAuthorization();
builder.Services.AddRazorComponents();

var app = builder.Build();
using (var scope = app.Services.CreateScope())
    AccessSchema.Upgrade(scope.ServiceProvider.GetRequiredService<AccessDb>());
app.UseStatusCodePages(async status =>
{
    var response = status.HttpContext.Response;
    var action = status.HttpContext.Request.RouteValues["action"] as string;
    var ledger = action is "ledger-entry" or "ledger-budget";
    var destination = ledger ? "/ledger" : "/";
    var (title, message) = response.StatusCode switch
    {
        400 => ("Please reload the page", "The form expired or contained invalid information. No changes were saved."),
        403 => ("Access unavailable", "Your permissions may have changed. This action was blocked and no changes were saved."),
        404 => ("Page unavailable", "The page or invitation could not be found."),
        409 when ledger => ("Check the latest ledger", "This form conflicts with a saved change. Reopen the ledger and review the current amount before submitting again."),
        409 => ("Please check the latest changes", "This action conflicted with the current household or account settings. Refresh and try again."),
        _ => ("Request unsuccessful", "Check the dashboard before retrying.")
    };
    response.ContentType = "text/html; charset=utf-8";
    await response.WriteAsync($"""
        <!doctype html><html lang="en"><head><meta charset="utf-8">
        <meta name="viewport" content="width=device-width,initial-scale=1">
        <title>{title} · Finance Manager</title><link rel="stylesheet" href="/household.css"></head>
        <body><main class="problem"><section><span class="badge">Finance Manager</span>
        <h1>{title}</h1><p>{message}</p><a href="{destination}">Return to dashboard</a></section></main></body></html>
        """);
});
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-cache, no-store";
    context.Response.Headers.Pragma = "no-cache";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    if (HttpMethods.IsPost(context.Request.Method))
    {
        var csrf = context.RequestServices.GetRequiredService<IAntiforgery>();
        if (!context.Request.HasFormContentType || !await csrf.IsRequestValidAsync(context))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }
    }
    await next();
});
app.MapPost("/account/{action}", Accounts.Handle);
app.MapPost("/h/{homeId:guid}/{action}", HouseholdActions.Handle);
app.MapStaticAssets();
app.MapRazorComponents<App>();
app.Run();
