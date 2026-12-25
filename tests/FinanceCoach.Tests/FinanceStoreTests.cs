using FinanceCoach.Data;
using FinanceCoach.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace FinanceCoach.Tests;

public sealed class FinanceStoreTests : IDisposable, IDbContextFactory<FinanceDb>, ICurrentUser
{
    private string _userId = "first";
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly FinanceStore _store;

    public FinanceStoreTests()
    {
        _connection.Open();
        using var db = CreateDbContext();
        db.Database.Migrate();
        _store = new(this, this);
    }

    public FinanceDb CreateDbContext() => new(new DbContextOptionsBuilder<FinanceDb>().UseSqlite(_connection).Options);
    public Task<string> GetIdAsync() => Task.FromResult(_userId);
    public void Dispose() => _connection.Dispose();

    private const string Header = "Date,Description,Amount\n";

    [Fact]
    public async Task Overlapping_statements_add_only_new_lines()
    {
        // Two identical coffees on one day are both real.
        await _store.ImportAsync("a.csv", "Main", Header + "01/12/2026,COFFEE,-100.25\n01/12/2026,COFFEE,-100.25");
        var second = await _store.ImportAsync("b.csv", "Main", Header + "01/12/2026,COFFEE,-100.25\n01/12/2026,COFFEE,-100.25\n01/12/2026,COFFEE,-100.25\n02/12/2026,TEA,-5");
        var otherAccount = await _store.ImportAsync("c.csv", "Card", Header + "02/12/2026,TEA,-5");

        Assert.Equal((2, 2), (second.Added, second.Duplicates));
        Assert.Equal(1, otherAccount.Added);
        Assert.Equal(-310.75m, (await _store.GetTransactionsAsync()).Sum(t => t.Amount));
    }

    [Fact]
    public async Task A_picked_category_is_remembered_for_the_merchant()
    {
        await _store.ImportAsync("a.csv", "Main", Header + "01/12/2026,KARIM STORE 11,-10\n02/12/2026,KARIM STORE 12,-20\n03/12/2026,KARIM STORE 13,5");
        var id = (await _store.GetTransactionsAsync()).First(t => t.Amount == -10).Id;

        Assert.Equal(2, await _store.SetCategoryAsync(id, "Groceries"));
        await _store.ImportAsync("b.csv", "Main", Header + "04/12/2026,KARIM STORE 99,-30");

        var all = await _store.GetTransactionsAsync();
        Assert.All(all.Where(t => t.Amount < 0), t => Assert.Equal("Groceries", t.Category));
        Assert.Equal("Income", all.Single(t => t.Amount > 0).Category);
    }

    [Fact]
    public async Task Removing_an_import_removes_its_transactions()
    {
        await _store.ImportAsync("a.csv", "Main", Header + "01/12/2026,A,-10");
        await _store.ImportAsync("b.csv", "Main", Header + "02/12/2026,B,-20");
        await _store.DeleteImportAsync((await _store.GetImportsAsync()).Single(i => i.FileName == "a.csv").Id);
        Assert.Equal("B", Assert.Single(await _store.GetTransactionsAsync()).Description);
    }

    [Fact]
    public async Task Users_cannot_see_or_change_each_others_data()
    {
        await _store.ImportAsync("a.csv", "Main", Header + "01/12/2026,KARIM STORE,-10");
        var transaction = Assert.Single(await _store.GetTransactionsAsync());
        var import = Assert.Single(await _store.GetImportsAsync());
        await _store.SetCategoryAsync(transaction.Id, "Groceries");

        _userId = "second";
        Assert.Empty(await _store.GetTransactionsAsync());
        Assert.Empty(await _store.GetImportsAsync());
        Assert.Equal(0, await _store.SetCategoryAsync(transaction.Id, "Travel"));
        await _store.DeleteImportAsync(import.Id);
        // Same file: not a duplicate for this user, and the first user's rule doesn't apply.
        Assert.Equal(1, (await _store.ImportAsync("a.csv", "Main", Header + "01/12/2026,KARIM STORE,-10")).Added);
        Assert.Equal("Other", Assert.Single(await _store.GetTransactionsAsync()).Category);

        _userId = "first";
        Assert.Equal("Groceries", Assert.Single(await _store.GetTransactionsAsync()).Category);
    }

    [Fact]
    public async Task Without_a_user_nothing_is_visible_or_saved()
    {
        await _store.ImportAsync("a.csv", "Main", Header + "01/12/2026,A,-10");
        await using var db = CreateDbContext();
        Assert.Empty(await db.Transactions.ToListAsync());
        db.MerchantRules.Add(new() { MerchantKey = "X", Category = "Other" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Coach_requests_stop_at_both_limits_and_start_again()
    {
        var clock = new Clock { Now = new(2026, 12, 30, 23, 0, 0, TimeSpan.Zero) };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Coach:PerUserPerDay"] = "2", ["Coach:TotalPerMonth"] = "3" }).Build();
        var limiter = new CoachLimiter(this, config, clock);

        var burst = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => limiter.TryTakeAsync("first")));
        Assert.Equal(2, burst.Count(b => b.Request is not null));
        Assert.Equal(0, await limiter.LeftTodayAsync("first"));

        // Another user still has a turn. A returned request can be used again. Then the month is used up.
        await limiter.GiveBackAsync((await limiter.TryTakeAsync("second")).Request!.Value);
        Assert.NotNull((await limiter.TryTakeAsync("second")).Request);
        clock.Now = clock.Now.AddDays(1);
        Assert.Contains("month", (await limiter.TryTakeAsync("first")).Refused);
        clock.Now = clock.Now.AddDays(1);
        Assert.Equal(2, await limiter.LeftTodayAsync("first"));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
