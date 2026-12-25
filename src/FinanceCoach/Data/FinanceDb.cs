using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace FinanceCoach.Data;

public class FinanceDb(DbContextOptions<FinanceDb> options) : IdentityUserContext<IdentityUser>(options)
{
    /// <summary>
    /// Whose data this context can see. Every query on an <see cref="IOwned"/> table is filtered by it,
    /// so forgetting a "where" can't show one user another user's money. Unset means no rows.
    /// </summary>
    public string? UserId { get; set; }

    public DbSet<Transaction> Transactions => Set<Transaction>();
    public DbSet<StatementImport> Imports => Set<StatementImport>();
    public DbSet<MerchantRule> MerchantRules => Set<MerchantRule>();
    public DbSet<CoachRequest> CoachRequests => Set<CoachRequest>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);

        // SQLite has no decimal type, so amounts are stored as whole paisa/cents.
        model.Entity<Transaction>().Property(t => t.Amount)
            .HasConversion(v => (long)(v * 100m), v => v / 100m);
        model.Entity<Transaction>().HasIndex(t => new { t.UserId, t.Date });
        model.Entity<Transaction>().HasOne(t => t.StatementImport).WithMany(i => i.Transactions)
            .OnDelete(DeleteBehavior.Cascade);
        model.Entity<StatementImport>().HasIndex(i => i.UserId);
        model.Entity<MerchantRule>().HasIndex(r => new { r.UserId, r.MerchantKey, r.IsMoneyIn }).IsUnique();
        model.Entity<CoachRequest>().HasIndex(r => r.SentAtUtc);

        model.Entity<Transaction>().HasQueryFilter(t => t.UserId == UserId);
        model.Entity<StatementImport>().HasQueryFilter(i => i.UserId == UserId);
        model.Entity<MerchantRule>().HasQueryFilter(r => r.UserId == UserId);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancel = default)
    {
        foreach (var entry in ChangeTracker.Entries<IOwned>().Where(e => e.State == EntityState.Added))
            entry.Entity.UserId = UserId ?? throw new InvalidOperationException("Set UserId before saving a user's data.");
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancel);
    }
}
