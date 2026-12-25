using System.Security.Cryptography;
using System.Text;
using FinanceCoach.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FinanceCoach.Services;

public class Accounts(UserManager<IdentityUser> users, IDbContextFactory<FinanceDb> factory, IConfiguration config)
{
    private readonly string? _inviteCode = config["Accounts:InviteCode"];

    public bool NeedsInviteCode => !string.IsNullOrWhiteSpace(_inviteCode);

    /// <summary>With an invite code, anyone who has it can sign up. Without one, only the first account can be created.</summary>
    public async Task<bool> IsSignUpOpenAsync() => NeedsInviteCode || !await users.Users.AnyAsync();

    /// <summary>Returns the new user, or the reason it wasn't created.</summary>
    public async Task<(IdentityUser? User, string? Error)> SignUpAsync(string email, string password, string? inviteCode)
    {
        if (!await IsSignUpOpenAsync()) return (null, "Sign-up is closed.");
        if (NeedsInviteCode && !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(Encoding.UTF8.GetBytes(inviteCode?.Trim() ?? "")), SHA256.HashData(Encoding.UTF8.GetBytes(_inviteCode!.Trim()))))
            return (null, "That invite code isn't right.");

        var isFirst = !await users.Users.AnyAsync();
        var user = new IdentityUser { UserName = email, Email = email };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            return (null, string.Join(" ", result.Errors.Where(e => e.Code != "DuplicateUserName").Select(e => e.Description)));

        if (isFirst)
        {
            // Data saved before the app had accounts goes to whoever signs up first.
            await using var db = await factory.CreateDbContextAsync();
            await db.Transactions.IgnoreQueryFilters().Where(t => t.UserId == "").ExecuteUpdateAsync(s => s.SetProperty(t => t.UserId, user.Id));
            await db.Imports.IgnoreQueryFilters().Where(t => t.UserId == "").ExecuteUpdateAsync(s => s.SetProperty(t => t.UserId, user.Id));
            await db.MerchantRules.IgnoreQueryFilters().Where(t => t.UserId == "").ExecuteUpdateAsync(s => s.SetProperty(t => t.UserId, user.Id));
        }
        return (user, null);
    }

    public async Task DeleteAsync(IdentityUser user)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.UserId = user.Id;
        await db.Imports.ExecuteDeleteAsync(); // takes the transactions with it
        await db.MerchantRules.ExecuteDeleteAsync();
        await users.DeleteAsync(user);
    }

    /// <summary>For the server owner, because the app sends no email. Returns a new random password.</summary>
    public async Task<string?> ResetPasswordAsync(string email)
    {
        if (await users.FindByEmailAsync(email) is not { } user) return null;
        var password = RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyz23456789", 16);
        var result = await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), password);
        if (!result.Succeeded) throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        await users.SetLockoutEndDateAsync(user, null);
        return password;
    }
}
