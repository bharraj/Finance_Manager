using Finance.Web;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Hosting.WindowsServices;
using System.Net;

var service = WindowsServiceHelpers.IsWindowsService();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // Windows services can start in System32. Read assets and settings beside the published executable.
    ContentRootPath = service ? AppContext.BaseDirectory : null,
    EnvironmentName = service ? Environments.Production : null
});
builder.Services.AddWindowsService(options => options.ServiceName = "FinanceManager");

// Only the port is configurable until household authentication and HTTPS are ready.
var port = builder.Configuration.GetValue<int>("Household:Port");
if (port is < 1 or > 65535 || builder.Configuration.GetSection("Kestrel:Endpoints").Exists())
    throw new InvalidOperationException("Set Household:Port to a valid port. Additional endpoints are disabled.");
builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, port));

// Temporary demo state only. Revisit key persistence when introducing sign-in.
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

var app = builder.Build();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
