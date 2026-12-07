using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace Finance.Core;

public enum EntryKind { Income, Expense, Refund, Transfer }
public sealed record StatementRow(DateOnly Posted, string Description, long Cents, EntryKind Kind, string Category, string? BankId, int SourceLine);
public sealed record ParsedStatement(string FileHash, IReadOnlyList<StatementRow> Rows);

public static class StatementCsv
{
    private static readonly string[] Headers = ["date", "description", "amount", "currency", "type", "category", "transaction_id"];

    // The v1 contract is explicit rather than guessing how a bank represents debits.
    public static ParsedStatement Parse(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var stream = new MemoryStream(bytes);
        using var parser = new TextFieldParser(stream, new UTF8Encoding(false, true))
        {
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = true
        };
        parser.SetDelimiters(",");
        string[] Read(long line)
        {
            try { return parser.ReadFields() ?? []; }
            catch (MalformedLineException ex) { throw new FormatException($"Line {line}: invalid CSV quoting.", ex); }
        }

        if (!Read(1).SequenceEqual(Headers, StringComparer.OrdinalIgnoreCase))
            throw new FormatException($"Expected CSV header: {string.Join(",", Headers)}");

        var rows = new List<StatementRow>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        while (!parser.EndOfData)
        {
            var line = checked((int)parser.LineNumber);
            var f = Read(line);
            if (f.Length != Headers.Length)
                throw new FormatException($"Line {line}: expected {Headers.Length} columns.");
            if (!DateOnly.TryParseExact(f[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var posted))
                throw new FormatException($"Line {line}: use an ISO date (yyyy-MM-dd).");
            if (string.IsNullOrWhiteSpace(f[1])) throw new FormatException($"Line {line}: description is required.");
            if (f[3] != "CAD") throw new FormatException($"Line {line}: only posted CAD amounts are supported.");
            if (!decimal.TryParse(f[2], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var amount) || amount == 0 ||
                amount > long.MaxValue / 100m || amount < -long.MaxValue / 100m ||
                decimal.Truncate(amount * 100m) != amount * 100m)
                throw new FormatException($"Line {line}: expected a nonzero signed amount in whole cents.");

            var kind = f[4].ToLowerInvariant() switch
            {
                "income" => EntryKind.Income, "expense" => EntryKind.Expense,
                "refund" => EntryKind.Refund, "transfer" => EntryKind.Transfer,
                _ => throw new FormatException($"Line {line}: unsupported transaction type.")
            };
            if ((kind is EntryKind.Income or EntryKind.Refund) && amount < 0 || kind == EntryKind.Expense && amount > 0)
                throw new FormatException($"Line {line}: amount sign conflicts with transaction type.");

            var id = f[6].Length == 0 ? null : f[6];
            if (id is not null && !ids.Add(id))
                throw new FormatException($"Line {line}: duplicate transaction ID within this file.");
            rows.Add(new(posted, f[1], checked((long)(amount * 100m)), kind,
                f[5].Length == 0 || kind == EntryKind.Transfer ? "Uncategorized" : f[5], id, line));
        }
        if (rows.Count == 0) throw new FormatException("The CSV has no transaction rows.");
        return new(Convert.ToHexString(SHA256.HashData(bytes)), rows);
    }
}
