using FinanceCoach.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceCoach.Services;

/// <summary>Caps paid AI requests: a daily limit for each user and a monthly limit for everyone together.</summary>
public class CoachLimiter(IDbContextFactory<FinanceDb> factory, IConfiguration config, TimeProvider clock)
{
    private readonly int _perUserPerDay = config.GetValue("Coach:PerUserPerDay", 5);
    private readonly int _totalPerMonth = config.GetValue("Coach:TotalPerMonth", 100);

    // The app runs as one process, so this stops two clicks from both taking the last request.
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Counts the request before it is sent. Returns a reason instead when a limit is reached.</summary>
    public async Task<(int? Request, string? Refused)> TryTakeAsync(string userId)
    {
        await _gate.WaitAsync();
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            var (left, monthIsUsedUp) = await CountAsync(db, userId);
            if (monthIsUsedUp) return (null, "This app has used its AI requests for the month. They start again on the 1st.");
            if (left == 0) return (null, $"You've used your {_perUserPerDay} AI explanations for today. They start again at midnight UTC.");

            var request = new CoachRequest { UserId = userId, SentAtUtc = clock.GetUtcNow().UtcDateTime };
            db.CoachRequests.Add(request);
            await db.SaveChangesAsync();
            return (request.Id, null);
        }
        finally { _gate.Release(); }
    }

    /// <summary>For requests that Anthropic turned away, which aren't charged.</summary>
    public async Task GiveBackAsync(int request)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.CoachRequests.Where(r => r.Id == request).ExecuteDeleteAsync();
    }

    public async Task<int> LeftTodayAsync(string userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var (left, monthIsUsedUp) = await CountAsync(db, userId);
        return monthIsUsedUp ? 0 : left;
    }

    private async Task<(int Left, bool MonthIsUsedUp)> CountAsync(FinanceDb db, string userId)
    {
        var today = clock.GetUtcNow().UtcDateTime.Date;
        var month = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var used = await db.CoachRequests.CountAsync(r => r.UserId == userId && r.SentAtUtc >= today);
        var total = await db.CoachRequests.CountAsync(r => r.SentAtUtc >= month);
        return (Math.Max(0, _perUserPerDay - used), total >= _totalPerMonth);
    }
}
