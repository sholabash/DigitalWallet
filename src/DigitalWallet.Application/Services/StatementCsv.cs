using System.Globalization;
using System.Text;
using DigitalWallet.Application.DTOs;

namespace DigitalWallet.Application.Services;

/// <summary>Builds the CSV statement file (opens directly in Excel or Google Sheets).</summary>
internal static class StatementCsv
{
    private const string Header = "Date (UTC),Direction,Transaction,Note,Amount,Balance after,Currency,Transaction ID";

    public static byte[] Build(string currency, IEnumerable<LedgerEntryResponse> entries)
    {
        var csv = new StringBuilder().AppendLine(Header);

        foreach (var entry in entries)
        {
            // Money out is shown as a negative number, like a bank statement.
            var signedAmount = entry.Type == "Debit" ? -entry.Amount : entry.Amount;

            csv.Append(entry.CreatedAtUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',')
               .Append(entry.Type == "Debit" ? "Out" : "In").Append(',')
               .Append(entry.TransactionType).Append(',')
               .Append(Escape(entry.Note)).Append(',')
               // InvariantCulture: always "1234.50" - never "1234,50", which would break the columns.
               .Append(signedAmount.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
               .Append(entry.BalanceAfter.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
               .Append(currency).Append(',')
               .Append(entry.TransactionId.ToString())
               .AppendLine();
        }

        // UTF-8 with a BOM (byte-order mark) so Excel shows symbols like € and ₦ correctly.
        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(csv.ToString());
        return [.. preamble, .. body];
    }

    /// <summary>
    /// Makes a user-written value safe for CSV:
    ///  1. CSV injection: a note like "=HYPERLINK(...)" would run as a formula in Excel.
    ///     Values starting with = + - @ get a leading apostrophe, so Excel shows them as text.
    ///  2. Values with commas, quotes or line breaks are wrapped in quotes ("" escapes a quote).
    /// </summary>
    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        if (value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            value = "'" + value;

        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }
}
