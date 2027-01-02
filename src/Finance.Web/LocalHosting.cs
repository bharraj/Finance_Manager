using System.Net;
using System.Security.Cryptography.X509Certificates;

namespace Finance.Web;

internal static class LocalHosting
{
    public static void Configure(WebApplicationBuilder builder, bool service, int port)
    {
        var config = builder.Configuration.GetSection("Household");
        var address = config["LanAddress"];
        if (!service && address is not null)
            throw new InvalidOperationException("Only an installed service can enable home-network access.");

        if (!service)
        {
            builder.WebHost.ConfigureKestrel(server =>
                server.Listen(IPAddress.Loopback, port, endpoint => endpoint.UseHttps()));
            return;
        }

        // A service cannot rely on a developer's personal certificate or trust store.
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly);
        var thumbprint = config["CertificateThumbprint"] ??
            throw new InvalidOperationException("The service requires Household:CertificateThumbprint.");
        var certificate = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: true)
            .OfType<X509Certificate2>().SingleOrDefault();
        if (certificate is null || !certificate.HasPrivateKey || !certificate.MatchesHostname("localhost"))
            throw new InvalidOperationException("Provide a valid machine certificate for localhost with a private key.");

        IPAddress? lan = null;
        if (address is not null)
        {
            if (!IPAddress.TryParse(address, out lan) || !IsHomeAddress(lan) ||
                !certificate.MatchesHostname(lan.ToString()))
                throw new InvalidOperationException("Use a private IPv4 address covered by the service certificate.");
            builder.Configuration["AllowedHosts"] = $"localhost;127.0.0.1;{lan}";
        }
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.Listen(IPAddress.Loopback, port, endpoint => endpoint.UseHttps(certificate));
            if (lan is not null) server.Listen(lan, port, endpoint => endpoint.UseHttps(certificate));
        });
    }

    private static bool IsHomeAddress(IPAddress ip) => ip.GetAddressBytes() is
        [10, _, _, _] or [172, >= 16 and <= 31, _, _] or [192, 168, _, _];
}
