using System.Threading.RateLimiting;
using FinanceCoach.Components;
using FinanceCoach.Data;
using FinanceCoach.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

var dataFolder = builder.Configuration["DataFolder"] ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dataFolder);
var connection = builder.Configuration.GetConnectionString("Finance") ?? $"Data Source={Path.Combine(dataFolder, "finance.db")}";

services.AddRazorComponents().AddInteractiveServerComponents();
services.AddDbContextFactory<FinanceDb>(o => o.UseSqlite(connection));
services.AddSingleton(TimeProvider.System);
services.AddSingleton<Money>();
services.AddSingleton<CoachLimiter>();
services.AddSingleton<BackupService>();
services.AddHostedService(p => p.GetRequiredService<BackupService>());
services.AddScoped<ICurrentUser, CurrentUser>();
services.AddScoped<FinanceStore>();
services.AddScoped<CoachService>();
services.AddScoped<Accounts>();

// Accounts. The keys that protect the sign-in cookie are kept, so a restart doesn't sign everyone out.
services.AddDataProtection().SetApplicationName("FinanceCoach")
    .PersistKeysToFileSystem(Directory.CreateDirectory(Path.Combine(dataFolder, "keys")));
services.AddIdentityCore<IdentityUser>(o =>
{
    o.User.RequireUniqueEmail = true;
    o.Password.RequiredLength = 10;
    o.Password.RequireDigit = o.Password.RequireLowercase = o.Password.RequireUppercase = o.Password.RequireNonAlphanumeric = false;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
}).AddEntityFrameworkStores<FinanceDb>().AddSignInManager().AddDefaultTokenProviders();
services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/login";
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
});
services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));
services.AddCascadingAuthenticationState();
services.AddScoped<AuthenticationStateProvider, RevalidatingAuthState>();
// Every page needs a signed-in user unless it says otherwise.
services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Slows down password and invite code guessing.
services.AddRateLimiter(o =>
{
    o.AddPolicy("sign-in", http => HttpMethods.IsPost(http.Request.Method)
        ? RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "",
            _ => new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) })
        : RateLimitPartition.GetNoLimiter("read"));
    o.OnRejected = async (context, cancel) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsync("Too many attempts. Wait a minute, go back and try again.", cancel);
    };
});

var app = builder.Build();

using (var db = app.Services.GetRequiredService<IDbContextFactory<FinanceDb>>().CreateDbContext())
    db.Database.Migrate();

// Commands for the server owner, run instead of the website.
switch (args)
{
    case ["backup"]:
        Console.WriteLine($"Saved {await app.Services.GetRequiredService<BackupService>().BackUpNowAsync()}");
        return 0;
    case ["reset-password", var email]:
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var password = await scope.ServiceProvider.GetRequiredService<Accounts>().ResetPasswordAsync(email);
            Console.WriteLine(password is null ? $"There is no account for {email}." : $"New password for {email}: {password}");
            return password is null ? 1 : 0;
        }
}

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Error", createScopeForErrors: true);
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapStaticAssets().AllowAnonymous();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
return 0;
