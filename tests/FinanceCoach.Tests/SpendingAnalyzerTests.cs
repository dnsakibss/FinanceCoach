using FinanceCoach.Data;
using FinanceCoach.Services;

namespace FinanceCoach.Tests;

public class SpendingAnalyzerTests
{
    private static Transaction T(string date, string text, decimal amount, string category) => new()
    {
        Date = DateOnly.Parse(date), Description = text, Amount = amount, Category = category, MerchantKey = Categorizer.MerchantKey(text),
    };

    [Fact]
    public void Refunds_reduce_spending_and_transfers_do_not_count()
    {
        var r = SpendingAnalyzer.Build([
            T("2026-12-01", "Salary", 1000, "Income"), T("2026-12-02", "Daraz", -300, "Shopping"),
            T("2026-12-03", "Refund Daraz", 100, "Shopping"), T("2026-12-04", "DPS", -500, "Transfers")], new(2026, 12, 1));

        Assert.Equal((1000m, 200m, 800m), (r.MoneyIn, r.Spent, r.Left));
        Assert.Equal(200m, Assert.Single(r.Categories).Amount);
        Assert.Null(r.PreviousSpent);
    }

    [Fact]
    public void Unfinished_month_is_compared_with_the_same_days()
    {
        Transaction[] all = [
            T("2026-11-01", "a", -10, "Other"), T("2026-11-12", "b", -20, "Other"), T("2026-11-25", "c", -400, "Other"),
            T("2026-12-12", "d", -50, "Other")];

        var december = SpendingAnalyzer.Build(all, new(2026, 12, 1));
        Assert.Equal((12, 30m, 30m), (december.ThroughDay, december.PreviousSpent, december.Categories[0].Previous));
        Assert.Null(SpendingAnalyzer.Build(all, new(2026, 11, 1)).PreviousSpent);
    }

    [Fact]
    public void Month_that_is_only_partly_covered_is_not_compared() =>
        Assert.Null(SpendingAnalyzer.Build([T("2026-11-20", "a", -10, "Other"), T("2026-12-30", "b", -10, "Other")], new(2026, 12, 1)).PreviousSpent);

    [Fact]
    public void Finds_payments_that_repeat_monthly()
    {
        var r = SpendingAnalyzer.Build([
            T("2026-10-03", "Rent 1", -100, "Housing"), T("2026-11-03", "Rent 2", -100, "Housing"), T("2026-12-03", "Rent 3", -105, "Housing"),
            T("2026-10-03", "Shop", -10, "Shopping"), T("2026-11-03", "Shop", -90, "Shopping"), T("2026-12-03", "Shop", -40, "Shopping")], new(2026, 12, 1));
        Assert.Equal(105m, Assert.Single(r.Recurring).Amount);
    }
}
