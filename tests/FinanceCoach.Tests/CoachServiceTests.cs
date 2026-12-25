using FinanceCoach.Data;
using FinanceCoach.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinanceCoach.Tests;

public class CoachServiceTests
{
    [Fact]
    public void Summary_has_totals_but_no_descriptions()
    {
        var config = new ConfigurationBuilder().Build();
        var report = SpendingAnalyzer.Build([
            new Transaction { Date = new(2026, 12, 1), Description = "MAHMUD KARIM 01711", MerchantKey = "MAHMUD KARIM", Amount = -3000, Category = "Family and gifts" }],
            new(2026, 12, 1));

        var summary = new CoachService(config, new Money(config), null!, null!, NullLogger<CoachService>.Instance).BuildSummary(report);

        Assert.Contains("3000", summary);
        Assert.Contains("Family and gifts", summary);
        Assert.DoesNotContain("KARIM", summary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("01711", summary);
    }
}
