using FinanceCoach.Services;

namespace FinanceCoach.Tests;

public class CategorizerTests
{
    [Theory]
    [InlineData("POS 123 SHWAPNO DHANMONDI", -10, "Groceries")]
    [InlineData("PATHAO FOOD 991", -10, "Eating out")]
    [InlineData("PATHAO RIDE 991", -10, "Transport")]
    [InlineData("CURRENT ACCOUNT TRANSFER", -10, "Other")] // not "rent"
    [InlineData("SALARY DEC", 10, "Income")]
    [InlineData("SOMEONE SENT MONEY", 10, "Income")]
    [InlineData("REFUND DARAZ", 10, "Shopping")]
    [InlineData("OWN ACCOUNT TRANSFER", 10, "Transfers")]
    public void Picks_a_category(string text, decimal amount, string expected) =>
        Assert.Equal(expected, Categorizer.Categorize(text, amount));

    [Fact]
    public void Merchant_key_ignores_reference_numbers()
    {
        Assert.Equal(Categorizer.MerchantKey("POS 88121 Shwapno 03/12"), Categorizer.MerchantKey("POS 9 SHWAPNO 09/12"));
        Assert.Equal("", Categorizer.MerchantKey("123-456"));
    }
}
