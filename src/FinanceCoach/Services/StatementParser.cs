using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CsvHelper;
using CsvHelper.Configuration;

namespace FinanceCoach.Services;

public record StatementLine(DateOnly Date, string Description, decimal Amount);
public record SkippedRow(int Row, string Reason);
public record ParsedStatement(IReadOnlyList<StatementLine> Lines, IReadOnlyList<SkippedRow> Skipped, string DateOrder);

/// <summary>The file as a whole can't be read. The message is shown to the user.</summary>
public class StatementFormatException(string message) : Exception(message);

/// <summary>
/// Reads CSV statements from different banks. It looks for the header row by its column names,
/// so account details above the table are ignored.
/// </summary>
public static partial class StatementParser
{
    // Listed by preference: the first alias found in the header wins.
    private static readonly string[] DateNames = ["transaction date", "trans date", "txn date", "tran date", "date", "date time", "posting date", "value date"];
    private static readonly string[] TextNames = ["description", "particulars", "narration", "details", "transaction details", "transaction description", "merchant", "payee", "remarks", "reference", "name"];
    private static readonly string[] DebitNames = ["debit", "debits", "withdrawal", "withdrawals", "paid out", "money out", "dr"];
    private static readonly string[] CreditNames = ["credit", "credits", "deposit", "deposits", "paid in", "money in", "cr"];
    private static readonly string[] AmountNames = ["amount", "transaction amount", "value"];
    private static readonly string[] TypeNames = ["type", "dr cr", "cr dr", "debit credit", "transaction type"];

    private sealed record Columns(int Date, int Text, int Debit, int Credit, int Amount, int Type);

    /// <param name="positiveMeansSpending">Set for card statements that list purchases as plain positive numbers.</param>
    public static ParsedStatement Parse(string csv, bool positiveMeansSpending = false)
    {
        foreach (var delimiter in new[] { ",", ";", "\t" })
        {
            var rows = ReadRows(csv, delimiter);
            for (var i = 0; i < Math.Min(rows.Count, 60); i++)
                if (FindColumns(rows[i].Cells) is { } columns)
                    return ReadLines(rows.Skip(i + 1).ToList(), columns, positiveMeansSpending);
        }
        throw new StatementFormatException(
            "I couldn't find the table in this file. It needs a header row with a date, a description, and either an amount column or debit and credit columns.");
    }

    private static List<(int Row, string[] Cells)> ReadRows(string csv, string delimiter)
    {
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = delimiter, BadDataFound = null, IgnoreBlankLines = true, TrimOptions = TrimOptions.Trim,
        };
        using var parser = new CsvParser(new StringReader(csv), config);
        var rows = new List<(int, string[])>();
        while (parser.Read()) rows.Add((parser.RawRow, parser.Record ?? []));
        return rows;
    }

    private static Columns? FindColumns(string[] cells)
    {
        var names = cells.Select(NormalizeHeader).ToArray();
        int Find(string[] aliases) => aliases.Select(a => Array.IndexOf(names, a)).FirstOrDefault(i => i >= 0, -1);

        var c = new Columns(Find(DateNames), Find(TextNames), Find(DebitNames), Find(CreditNames), Find(AmountNames), Find(TypeNames));
        var hasMoney = c.Amount >= 0 || (c.Debit >= 0 && c.Credit >= 0);
        return c.Date >= 0 && c.Text >= 0 && hasMoney ? c : null;
    }

    private static string NormalizeHeader(string header)
    {
        var words = NonLetters().Replace(Parentheses().Replace(header.ToLowerInvariant(), " "), " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not ("bdt" or "tk" or "taka" or "usd" or "inr" or "eur" or "gbp")).ToList();
        if (words.Count > 1 && words[^1] == "amount" && words[0] != "transaction") words.RemoveAt(words.Count - 1);
        return string.Join(' ', words);
    }

    private static ParsedStatement ReadLines(List<(int Row, string[] Cells)> rows, Columns c, bool positiveMeansSpending)
    {
        static string Cell(string[] cells, int i) => i >= 0 && i < cells.Length ? cells[i].Trim() : "";

        var monthFirst = IsMonthFirst(rows.Select(r => Cell(r.Cells, c.Date)));
        var lines = new List<StatementLine>();
        var skipped = new List<SkippedRow>();
        var twoColumns = c.Debit >= 0 && c.Credit >= 0;
        var directionKnown = twoColumns || positiveMeansSpending;

        foreach (var (row, cells) in rows)
        {
            if (cells.All(string.IsNullOrWhiteSpace)) continue;
            if (ParseDate(Cell(cells, c.Date), monthFirst) is not { } date)
            {
                skipped.Add(new(row, $"no readable date (\"{Shorten(string.Join(" ", cells.Where(x => x != "")))}\")"));
                continue;
            }

            decimal amount;
            if (twoColumns)
            {
                if (!TryAmount(Cell(cells, c.Debit), out var debit, out _) || !TryAmount(Cell(cells, c.Credit), out var credit, out _))
                {
                    skipped.Add(new(row, "the amount isn't a number I can read"));
                    continue;
                }
                amount = Math.Abs(credit) - Math.Abs(debit);
            }
            else
            {
                if (!TryAmount(Cell(cells, c.Amount), out amount, out var marked))
                {
                    skipped.Add(new(row, "the amount isn't a number I can read"));
                    continue;
                }
                var type = NonLetters().Replace(Cell(cells, c.Type).ToLowerInvariant(), " ").Trim();
                if (type is "dr" or "d" or "debit") { amount = -Math.Abs(amount); directionKnown = true; }
                else if (type is "cr" or "c" or "credit") { amount = Math.Abs(amount); directionKnown = true; }
                else
                {
                    if (marked || amount < 0) directionKnown = true;
                    if (positiveMeansSpending) amount = -amount;
                }
            }

            if (amount == 0) { skipped.Add(new(row, "no money moved")); continue; }
            var text = Spaces().Replace(Cell(cells, c.Text), " ");
            lines.Add(new(date, text == "" ? "(no description)" : text.Length > 500 ? text[..500] : text, amount));
        }

        if (lines.Count == 0) throw new StatementFormatException("I found the table, but no row had both a date and an amount I could read.");
        if (!directionKnown)
            throw new StatementFormatException(
                "Every amount in this file is a plain positive number, so I can't tell spending from income. If these are purchases, tick \"Positive amounts are spending\" and import it again.");
        return new(lines, skipped, monthFirst ? "month first" : "day first");
    }

    /// <summary>Day-first unless the file proves otherwise, for example with 12/25/2026.</summary>
    private static bool IsMonthFirst(IEnumerable<string> dates)
    {
        var parts = dates.Select(d => NumericDate().Match(d)).Where(m => m.Success)
            .Select(m => (First: int.Parse(m.Groups[1].Value), Second: int.Parse(m.Groups[2].Value))).ToList();
        return parts.Any(p => p.Second > 12) && !parts.Any(p => p.First > 12);
    }

    private static readonly string[] NamedFormats =
        ["yyyy-M-d", "yyyy/M/d", "d MMM yyyy", "d MMMM yyyy", "d MMM yy", "MMM d yyyy", "MMMM d yyyy"];

    private static DateOnly? ParseDate(string value, bool monthFirst)
    {
        value = TimePart().Replace(value, "").Trim();
        var numeric = NumericDate().Match(value);
        if (numeric.Success && numeric.Length == value.Length)
        {
            var a = int.Parse(numeric.Groups[1].Value);
            var b = int.Parse(numeric.Groups[2].Value);
            var year = int.Parse(numeric.Groups[3].Value);
            if (year < 100) year += 2000;
            var (day, month) = monthFirst ? (b, a) : (a, b);
            return month is >= 1 and <= 12 && year is >= 1900 and <= 9998 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
                ? new DateOnly(year, month, day) : null;
        }
        if (DateOnly.TryParseExact(value, NamedFormats[..2], CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)) return iso;
        var words = Spaces().Replace(value.Replace('-', ' ').Replace('/', ' ').Replace(',', ' '), " ").Trim();
        return DateOnly.TryParseExact(words, NamedFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var named) ? named : null;
    }

    /// <summary>Accepts 1,23,456.00, (500), 500 DR and ৳500. An empty cell is zero.</summary>
    /// <param name="marked">True when the text itself says which way the money went.</param>
    private static bool TryAmount(string value, out decimal amount, out bool marked)
    {
        amount = 0;
        marked = false;
        if (value is "" or "-") return true;

        var text = CurrencyMarks().Replace(value, "").Trim();
        var negative = false;
        if (text.StartsWith('(') && text.EndsWith(')')) { negative = marked = true; text = text[1..^1]; }
        var suffix = DrCr().Match(text);
        if (suffix.Success)
        {
            marked = true;
            negative = suffix.Value.Trim().StartsWith("d", StringComparison.OrdinalIgnoreCase);
            text = text[..suffix.Index];
        }
        text = text.Trim().Replace('\u2212', '-');
        if (text.StartsWith('-') || text.EndsWith('-')) { negative = marked = true; text = text.Trim('-'); }
        else if (text.StartsWith('+')) { marked = true; text = text[1..]; }
        text = text.Trim();

        // Strict on purpose: 1.234,56 must be reported, not read as 1.23.
        if (!PlainNumber().IsMatch(text) ||
            !decimal.TryParse(text.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount) ||
            amount > 1_000_000_000_000m) return false;
        if (negative) amount = -amount;
        return true;
    }

    private static string Shorten(string s) => s.Length > 60 ? s[..60] + "…" : s;

    public static string Decode(byte[] file)
    {
        var start = file.AsSpan();
        if (start.StartsWith("PK"u8) || start.StartsWith("%PDF"u8) || start.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0]))
            throw new StatementFormatException("This is an Excel or PDF file. Save it as CSV first, then import the CSV.");
        using var reader = new StreamReader(new MemoryStream(file), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"\([^)]*\)")] private static partial Regex Parentheses();
    [GeneratedRegex(@"[^a-z]+")] private static partial Regex NonLetters();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^([0-9]{1,2})[/\-.]([0-9]{1,2})[/\-.]([0-9]{4}|[0-9]{2})(?![0-9])")] private static partial Regex NumericDate();
    [GeneratedRegex(@"(\s+|T)[0-9]{1,2}:[0-9]{2}.*$")] private static partial Regex TimePart();
    [GeneratedRegex(@"৳|\$|€|£|₹|\b(BDT|USD|INR|EUR|GBP|Tk)\b\.?", RegexOptions.IgnoreCase)] private static partial Regex CurrencyMarks();
    [GeneratedRegex(@"\s*\b?(dr|cr)\.?$", RegexOptions.IgnoreCase)] private static partial Regex DrCr();
    [GeneratedRegex(@"^([0-9]+|[0-9]{1,3}(,[0-9]{2,3})*,[0-9]{3})?(\.[0-9]{1,2}0*)?(?<=[0-9])$")] private static partial Regex PlainNumber();
}
