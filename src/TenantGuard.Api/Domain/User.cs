namespace TenantGuard.Api.Domain;

/// <summary>
/// A person who signs in to one tenant. Users are provisioned by the platform, not by tenants themselves,
/// so this is not <see cref="ITenantOwned"/>: sign-in has to find a user before any tenant is known.
/// </summary>
public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TenantId { get; set; }

    public required string Email
    {
        get;
        set
        {
            field = value;
            NormalizedEmail = Normalize(value);
        }
    }

    /// <summary>Unique across all tenants; sign-in looks users up by it.</summary>
    public string NormalizedEmail { get; private set; } = string.Empty;

    [Sensitive]
    public string PasswordHash { get; set; } = string.Empty;

    public required string Role { get; set; }

    public bool IsActive { get; set; } = true;

    public int FailedSignIns { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public static string Normalize(string email) => email.Trim().ToUpperInvariant();
}
