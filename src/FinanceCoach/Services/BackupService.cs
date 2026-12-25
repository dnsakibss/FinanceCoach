using FinanceCoach.Data;
using Microsoft.EntityFrameworkCore;

namespace FinanceCoach.Services;

/// <summary>Writes one consistent copy of the database a day while the app runs, and keeps the newest ones.</summary>
public class BackupService(IDbContextFactory<FinanceDb> factory, IConfiguration config, IHostEnvironment host, ILogger<BackupService> log)
    : BackgroundService
{
    private readonly string _folder = config["Backups:Folder"]
        ?? Path.Combine(config["DataFolder"] ?? Path.Combine(host.ContentRootPath, "App_Data"), "backups");
    private readonly int _keep = Math.Max(1, config.GetValue("Backups:Keep", 14));

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                if (!File.Exists(PathFor(DateTime.UtcNow))) await BackUpAsync(PathFor(DateTime.UtcNow), stopping);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "The backup failed. It is tried again in an hour."); }
        }
        while (await timer.WaitForNextTickAsync(stopping));
    }

    /// <summary>A copy made right now, beside the daily ones.</summary>
    public async Task<string> BackUpNowAsync()
    {
        var path = Path.Combine(_folder, $"finance-{DateTime.UtcNow:yyyy-MM-dd-HHmmss}.db");
        await BackUpAsync(path, CancellationToken.None);
        return path;
    }

    private string PathFor(DateTime day) => Path.Combine(_folder, $"finance-{day:yyyy-MM-dd}.db");

    private async Task BackUpAsync(string path, CancellationToken cancel)
    {
        Directory.CreateDirectory(_folder);
        var partial = path + ".partial";
        File.Delete(partial);
        await using (var db = await factory.CreateDbContextAsync(cancel))
            await db.Database.ExecuteSqlAsync($"VACUUM INTO {partial}", cancel);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(partial, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(partial, path, overwrite: true); // a file with the final name is always complete
        log.LogInformation("Backed up the database to {Path}", path);

        foreach (var old in Directory.GetFiles(_folder, "finance-*.db").OrderDescending(StringComparer.Ordinal).Skip(_keep)) File.Delete(old);
    }
}
