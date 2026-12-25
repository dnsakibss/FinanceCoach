using FinanceCoach.Data;

namespace FinanceCoach.Services;

public record CategorySpend(string Category, decimal Amount, decimal? Previous);
public record MonthTotal(DateOnly Month, decimal Spent);
public record RecurringPayment(string Merchant, string Category, decimal Amount);

public record MonthReport(
    DateOnly Month, decimal MoneyIn, decimal Spent,
    IReadOnlyList<CategorySpend> Categories,
    /// <summary>Spending in the month before, over the same days. Null when that month isn't covered.</summary>
    decimal? PreviousSpent,
    /// <summary>Set when the month has data only up to this day, so both months are compared up to it.</summary>
    int? ThroughDay,
    IReadOnlyList<Transaction> Biggest,
    IReadOnlyList<RecurringPayment> Recurring,
    IReadOnlyList<MonthTotal> Trend)
{
    public decimal Left => MoneyIn - Spent;
}

/// <summary>All the arithmetic lives here, in plain C#. The AI only explains these numbers.</summary>
public static class SpendingAnalyzer
{
    public static DateOnly MonthOf(DateOnly d) => new(d.Year, d.Month, 1);

    public static MonthReport Build(IReadOnlyCollection<Transaction> all, DateOnly month)
    {
        month = MonthOf(month);
        var current = all.Where(t => MonthOf(t.Date) == month).ToList();
        var previousMonth = month.AddMonths(-1);
        var lastDay = DateTime.DaysInMonth(month.Year, month.Month);

        // The newest month is often unfinished. Compare 1-12 December with 1-12 November, not with all of it.
        int? throughDay = null;
        if (current.Count > 0 && MonthOf(all.Max(t => t.Date)) == month && current.Max(t => t.Date.Day) < lastDay - 2)
            throughDay = current.Max(t => t.Date.Day);

        var covered = all.Count > 0 && all.Min(t => t.Date) <= previousMonth.AddDays(4) && all.Any(t => MonthOf(t.Date) == previousMonth);
        var previous = covered
            ? all.Where(t => MonthOf(t.Date) == previousMonth && t.Date.Day <= (throughDay ?? 31)).ToList()
            : null;

        var before = previous is null ? null : ByCategory(previous);
        var categories = ByCategory(current)
            .Select(c => new CategorySpend(c.Key, c.Value, before?.GetValueOrDefault(c.Key)))
            .OrderByDescending(c => c.Amount).ToList();

        var first = all.Count > 0 ? MonthOf(all.Min(t => t.Date)) : month;
        var trend = Enumerable.Range(-5, 6).Select(month.AddMonths).Where(m => m >= first)
            .Select(m => new MonthTotal(m, Spent(all.Where(t => MonthOf(t.Date) == m)))).ToList();

        return new(month,
            current.Where(t => t.Category == Categories.Income).Sum(t => t.Amount),
            Spent(current), categories,
            previous is null ? null : Spent(previous), throughDay,
            current.Where(t => t.Amount < 0 && Categories.IsSpending(t.Category)).OrderBy(t => t.Amount).ThenBy(t => t.Id).Take(5).ToList(),
            FindRecurring(all, month), trend);
    }

    /// <summary>Refunds are positive, so they reduce what was spent.</summary>
    private static decimal Spent(IEnumerable<Transaction> items) =>
        -items.Where(t => Categories.IsSpending(t.Category)).Sum(t => t.Amount);

    private static Dictionary<string, decimal> ByCategory(IEnumerable<Transaction> items) =>
        items.Where(t => Categories.IsSpending(t.Category)).GroupBy(t => t.Category).ToDictionary(g => g.Key, g => -g.Sum(t => t.Amount));

    /// <summary>One payment a month to the same merchant, for three months in a row, within 10% of each other.</summary>
    private static List<RecurringPayment> FindRecurring(IEnumerable<Transaction> all, DateOnly month)
    {
        var start = month.AddMonths(-2);
        return all.Where(t => t.Amount < 0 && t.MerchantKey != "" && Categories.IsSpending(t.Category)
                              && t.Date >= start && MonthOf(t.Date) <= month)
            .GroupBy(t => t.MerchantKey)
            .Where(g => g.Count() == 3 && g.Select(t => MonthOf(t.Date)).Distinct().Count() == 3
                        && g.Max(t => -t.Amount) <= g.Min(t => -t.Amount) * 1.1m)
            .Select(g => g.OrderBy(t => t.Date).Last())
            .Select(t => new RecurringPayment(t.Description, t.Category, -t.Amount))
            .OrderByDescending(r => r.Amount).ToList();
    }
}
