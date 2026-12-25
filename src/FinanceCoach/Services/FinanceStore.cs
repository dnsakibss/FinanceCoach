using FinanceCoach.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceCoach.Services;

public record ImportResult(string FileName, int Added, int Duplicates, IReadOnlyList<SkippedRow> Skipped, string DateOrder);
public record ImportSummary(int Id, string FileName, string Account, DateTime ImportedAtUtc, int Count, DateOnly? From, DateOnly? To);

/// <summary>Reads and writes the signed-in user's data only.</summary>
public class FinanceStore(IDbContextFactory<FinanceDb> factory, ICurrentUser user)
{
    private async Task<FinanceDb> OpenAsync()
    {
        var db = await factory.CreateDbContextAsync();
        db.UserId = await user.GetIdAsync();
        return db;
    }

    public async Task<List<Transaction>> GetTransactionsAsync()
    {
        await using var db = await OpenAsync();
        return await db.Transactions.AsNoTracking().OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).ToListAsync();
    }

    public async Task<ImportResult> ImportAsync(string fileName, string account, string csv, bool positiveMeansSpending = false)
    {
        var parsed = StatementParser.Parse(csv, positiveMeansSpending);
        account = string.IsNullOrWhiteSpace(account) ? "Main account" : account.Trim();

        await using var db = await OpenAsync();
        var rules = await db.MerchantRules.ToDictionaryAsync(r => (r.MerchantKey, r.IsMoneyIn), r => r.Category);

        // Statements often overlap. If the file has a line twice and one copy is already saved, add only one more.
        var from = parsed.Lines.Min(l => l.Date);
        var to = parsed.Lines.Max(l => l.Date);
        var alreadySaved = (await db.Transactions
                .Where(t => t.StatementImport!.Account == account && t.Date >= from && t.Date <= to).ToListAsync())
            .CountBy(t => (t.Date, t.Description, t.Amount)).ToDictionary();

        var import = new StatementImport { FileName = fileName, Account = account, ImportedAtUtc = DateTime.UtcNow };
        var duplicates = 0;
        foreach (var line in parsed.Lines)
        {
            var identity = (line.Date, line.Description, line.Amount);
            if (alreadySaved.GetValueOrDefault(identity) > 0)
            {
                alreadySaved[identity]--;
                duplicates++;
                continue;
            }
            var key = Categorizer.MerchantKey(line.Description);
            import.Transactions.Add(new Transaction
            {
                Date = line.Date, Description = line.Description, Amount = line.Amount, MerchantKey = key,
                Category = rules.GetValueOrDefault((key, line.Amount > 0)) ?? Categorizer.Categorize(line.Description, line.Amount),
            });
        }

        if (import.Transactions.Count > 0)
        {
            db.Imports.Add(import);
            await db.SaveChangesAsync();
        }
        return new(fileName, import.Transactions.Count, duplicates, parsed.Skipped, parsed.DateOrder);
    }

    /// <summary>Changes a category, remembers it for this merchant, and returns how many transactions changed.</summary>
    public async Task<int> SetCategoryAsync(int transactionId, string category)
    {
        if (!Categories.All.Contains(category)) throw new ArgumentException("Unknown category.", nameof(category));
        await using var db = await OpenAsync();
        var chosen = await db.Transactions.SingleOrDefaultAsync(t => t.Id == transactionId);
        if (chosen is null) return 0;

        var same = new List<Transaction> { chosen };
        if (chosen.MerchantKey != "")
        {
            var moneyIn = chosen.Amount > 0;
            same = (await db.Transactions.Where(t => t.MerchantKey == chosen.MerchantKey).ToListAsync())
                .Where(t => t.Amount > 0 == moneyIn).ToList();
            var rule = await db.MerchantRules.SingleOrDefaultAsync(r => r.MerchantKey == chosen.MerchantKey && r.IsMoneyIn == moneyIn);
            if (rule is null) db.MerchantRules.Add(new() { MerchantKey = chosen.MerchantKey, IsMoneyIn = moneyIn, Category = category });
            else rule.Category = category;
        }
        var changed = same.Count(t => t.Category != category);
        foreach (var t in same) t.Category = category;
        await db.SaveChangesAsync();
        return changed;
    }

    public async Task<List<ImportSummary>> GetImportsAsync()
    {
        await using var db = await OpenAsync();
        return await db.Imports.OrderByDescending(i => i.Id)
            .Select(i => new ImportSummary(i.Id, i.FileName, i.Account, i.ImportedAtUtc, i.Transactions.Count,
                i.Transactions.Min(t => (DateOnly?)t.Date), i.Transactions.Max(t => (DateOnly?)t.Date)))
            .ToListAsync();
    }

    public async Task DeleteImportAsync(int id)
    {
        await using var db = await OpenAsync();
        await db.Imports.Where(i => i.Id == id).ExecuteDeleteAsync();
    }
}
