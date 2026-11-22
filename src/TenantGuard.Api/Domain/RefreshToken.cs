namespace TenantGuard.Api.Domain;

/// <summary>
/// An opaque refresh token. Only its SHA-256 hash is stored. Tokens issued from one sign-in share a family,
/// so a reused (stolen) token can take the whole family down.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public Guid FamilyId { get; set; }

    public required string TokenHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Set when the token is used (rotated) or revoked. A token is valid for exactly one use.</summary>
    public DateTimeOffset? RevokedAt { get; set; }
}
