using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;

namespace Finance.Web;

public static class Codes
{
    public static string New() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    public static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant())));
}

// One display after redirect. Only a short-lived receipt travels in the URL.
public sealed class CodeDisplay(IMemoryCache cache)
{
    private readonly object gate = new();
    public string Put(Person person, string kind, string code)
    {
        var receipt = Guid.NewGuid();
        cache.Set((person.Id, kind, receipt), code, TimeSpan.FromMinutes(2));
        return receipt.ToString();
    }

    public string? Take(Person person, string kind, string? receipt)
    {
        if (!Guid.TryParse(receipt, out var key)) return null;
        lock (gate)
        {
            var slot = (person.Id, kind, key);
            var code = cache.Get<string>(slot);
            cache.Remove(slot);
            return code;
        }
    }
}
