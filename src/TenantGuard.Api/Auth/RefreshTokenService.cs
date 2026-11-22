using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TenantGuard.Api.Data;
using TenantGuard.Api.Domain;

namespace TenantGuard.Api.Auth;

/// <summary>
/// Refresh tokens with rotation and reuse detection. Each token works once; using it returns a new one in the
/// same family. If a used token comes back, someone else has a copy, so the whole family is revoked and both
/// the thief and the real user have to sign in again.
/// </summary>
public sealed class RefreshTokenService(AppDbContext db, IOptions<JwtOptions> options, TimeProvider clock)
{
    public async Task<string> IssueAsync(User user, CancellationToken cancellationToken) =>
        await IssueAsync(user.Id, familyId: Guid.NewGuid(), cancellationToken);

    /// <returns>The user and a new refresh token, or null when the token is unknown, expired, reused or the
    /// account is no longer allowed to sign in.</returns>
    public async Task<(User User, string RefreshToken)?> RotateAsync(string presented, CancellationToken cancellationToken)
    {
        var hash = Hash(presented);
        var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (token is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        if (token.RevokedAt is not null)
        {
            await RevokeFamilyAsync(token.FamilyId, now, cancellationToken);
            return null;
        }

        if (token.ExpiresAt <= now)
        {
            return null;
        }

        // The account may have changed since sign-in; check it again on every refresh.
        var user = await db.Users.IgnoreQueryFilters([AppDbContext.TenantFilter])
            .SingleOrDefaultAsync(u => u.Id == token.UserId, cancellationToken);
        var tenantActive = user is not null && await db.Tenants.AnyAsync(t => t.Id == user.TenantId && t.IsActive, cancellationToken);
        if (user is null || !user.IsActive || !tenantActive)
        {
            await RevokeFamilyAsync(token.FamilyId, now, cancellationToken);
            return null;
        }

        token.RevokedAt = now;
        var next = await IssueAsync(user.Id, token.FamilyId, cancellationToken);
        return (user, next);
    }

    /// <summary>Signs out every session that came from the same sign-in as this token.</summary>
    public async Task RevokeAsync(string presented, CancellationToken cancellationToken)
    {
        var hash = Hash(presented);
        var familyId = await db.RefreshTokens.Where(t => t.TokenHash == hash).Select(t => (Guid?)t.FamilyId).SingleOrDefaultAsync(cancellationToken);
        if (familyId is { } family)
        {
            await RevokeFamilyAsync(family, clock.GetUtcNow(), cancellationToken);
        }
    }

    private async Task<string> IssueAsync(Guid userId, Guid familyId, CancellationToken cancellationToken)
    {
        var raw = Base64Url(RandomNumberGenerator.GetBytes(32));
        var now = clock.GetUtcNow();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = userId,
            FamilyId = familyId,
            TokenHash = Hash(raw),
            CreatedAt = now,
            ExpiresAt = now.Add(options.Value.RefreshTokenLifetime),
        });
        await db.SaveChangesAsync(cancellationToken);
        return raw;
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var live = await db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var token in live)
        {
            token.RevokedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    // Only the hash is stored, so a copy of the database does not hand out working tokens.
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
