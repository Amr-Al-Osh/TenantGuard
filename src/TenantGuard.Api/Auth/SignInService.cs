using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TenantGuard.Api.Data;
using TenantGuard.Api.Domain;

namespace TenantGuard.Api.Auth;

public sealed record SignInResult(User? User, string? Error)
{
    public static SignInResult Failed { get; } = new(null, "invalid_credentials");

    public static SignInResult Locked { get; } = new(null, "locked");
}

public sealed class SignInService(AppDbContext db, IPasswordHasher<User> hasher, TimeProvider clock)
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public async Task<SignInResult> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        var normalized = User.Normalize(email);

        // No tenant is known before sign-in, so this is one of the few queries that looks across tenants.
        var user = await db.Users
            .IgnoreQueryFilters([AppDbContext.TenantFilter])
            .SingleOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);

        if (user is null)
        {
            // Spend the same time as a real check so response time does not reveal which emails exist.
            hasher.VerifyHashedPassword(DummyUser, DummyHash, password);
            return SignInResult.Failed;
        }

        var now = clock.GetUtcNow();
        if (user.LockedUntil > now)
        {
            // Locked accounts refuse even the right password, or the lock would only slow a guesser down.
            return SignInResult.Locked;
        }

        var tenantActive = await db.Tenants.AnyAsync(t => t.Id == user.TenantId && t.IsActive, cancellationToken);
        var verified = hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;

        if (!verified)
        {
            user.FailedSignIns++;
            if (user.FailedSignIns >= MaxFailedAttempts)
            {
                user.FailedSignIns = 0;
                user.LockedUntil = now.Add(LockoutDuration);
            }

            await db.SaveChangesAsync(cancellationToken);
            return SignInResult.Failed;
        }

        if (!user.IsActive || !tenantActive)
        {
            return SignInResult.Failed;
        }

        if (user.FailedSignIns != 0 || user.LockedUntil is not null)
        {
            user.FailedSignIns = 0;
            user.LockedUntil = null;
            await db.SaveChangesAsync(cancellationToken);
        }

        return new SignInResult(user, null);
    }

    private static readonly User DummyUser = new() { Email = string.Empty, Role = string.Empty };
    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(DummyUser, Guid.NewGuid().ToString());
}
