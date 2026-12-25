using FinanceCoach.Services;

namespace FinanceCoach.Tests;

public class StatementParserTests
{
    [Fact]
    public void Reads_debit_and_credit_columns_below_account_details()
    {
        var s = StatementParser.Parse("""
            Example Bank
            Account,1234

            Transaction Date,Particulars,Withdrawal (BDT),Deposit (BDT),Balance
            03/12/2026,HOUSE RENT,"1,25,000.50",,10
            04/12/2026,"SALARY, DEC",,"85,000.00",20
            ,Total,1,2,
            """);

        Assert.Equal([
            new(new(2026, 12, 3), "HOUSE RENT", -125000.50m),
            new(new(2026, 12, 4), "SALARY, DEC", 85000m)], s.Lines);
        Assert.Contains("Total", Assert.Single(s.Skipped).Reason);
    }

    [Theory]
    [InlineData("-500", -500)]
    [InlineData("(1,500.25)", -1500.25)]
    [InlineData("500 DR", -500)]
    [InlineData("500.00Cr", 500)]
    [InlineData("৳ -20", -20)]
    [InlineData("Tk. -20.5", -20.5)]
    [InlineData("+7", 7)]
    [InlineData("-.50", -.5)]
    public void Reads_amount_styles(string text, decimal expected) =>
        Assert.Equal(expected, StatementParser.Parse($"Date;Description;Amount\n2026-12-01;x;{text}").Lines[0].Amount);

    [Theory]
    [InlineData("1.234,56")]
    [InlineData("1.234")]
    [InlineData("12,34")]
    [InlineData("abc")]
    public void Reports_amounts_it_cannot_read_instead_of_guessing(string text)
    {
        var s = StatementParser.Parse($"Date;Description;Amount\n2026-12-01;ok;-1\n2026-12-01;bad;{text}");
        Assert.Single(s.Lines);
        Assert.Equal(3, Assert.Single(s.Skipped).Row);
    }

    [Theory]
    [InlineData("03/04/2026", 4, 3)]
    [InlineData("3-4-26", 4, 3)]
    [InlineData("2026-04-03", 4, 3)]
    [InlineData("03-Apr-2026", 4, 3)]
    [InlineData("\"Apr 3, 2026\"", 4, 3)]
    [InlineData("03/04/2026 14:55:10", 4, 3)]
    [InlineData("2026-04-03T14:55:10", 4, 3)]
    public void Reads_date_styles(string text, int month, int day) =>
        Assert.Equal(new DateOnly(2026, month, day), StatementParser.Parse($"Date,Description,Amount\n{text},x,-1").Lines[0].Date);

    [Fact]
    public void Switches_to_month_first_when_a_date_proves_it()
    {
        var s = StatementParser.Parse("Date,Description,Amount\n04/03/2026,x,-1\n04/25/2026,y,-1");
        Assert.Equal([new DateOnly(2026, 4, 3), new DateOnly(2026, 4, 25)], s.Lines.Select(l => l.Date));
        Assert.Equal("month first", s.DateOrder);
    }

    [Fact]
    public void Uses_the_type_column_for_direction()
    {
        var s = StatementParser.Parse("Date,Description,Amount,Dr/Cr\n01/12/2026,a,10,DR\n01/12/2026,b,20,CR");
        Assert.Equal([-10m, 20m], s.Lines.Select(l => l.Amount));
    }

    [Fact]
    public void Asks_when_direction_is_unknown()
    {
        const string csv = "Date,Description,Amount\n01/12/2026,a,10\n02/12/2026,b,20";
        Assert.Contains("Positive amounts are spending", Assert.Throws<StatementFormatException>(() => StatementParser.Parse(csv)).Message);
        Assert.All(StatementParser.Parse(csv, positiveMeansSpending: true).Lines, l => Assert.True(l.Amount < 0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello\nworld")]
    [InlineData("Date,Description,Amount\n")]
    public void Rejects_files_without_transactions(string csv) =>
        Assert.Throws<StatementFormatException>(() => StatementParser.Parse(csv));
}
