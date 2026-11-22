using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TenantGuard.Api.Domain;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Api.Auth;

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "tenantguard";

    public string Audience { get; set; } = "tenantguard";

    /// <summary>At least 32 bytes. Set it from a secret store or environment variable, never commit it.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(7);

    public SymmetricSecurityKey Key()
    {
        var bytes = Encoding.UTF8.GetBytes(SigningKey);
        if (bytes.Length < 32)
        {
            throw new InvalidOperationException($"{Section}:{nameof(SigningKey)} must be at least 32 bytes.");
        }

        return new SymmetricSecurityKey(bytes);
    }
}

/// <summary>
/// Issues short-lived access tokens. The tenant and the permissions travel inside the signed token, so the API
/// can authorize a request without a database round trip, and the tenant cannot be changed by the caller.
/// </summary>
public sealed class TokenService(IOptions<JwtOptions> options, TimeProvider clock)
{
    private readonly JwtOptions _options = options.Value;
    private readonly JsonWebTokenHandler _handler = new();

    public (string Token, DateTimeOffset ExpiresAt) CreateAccessToken(User user)
    {
        var now = clock.GetUtcNow();
        var expires = now.Add(_options.AccessTokenLifetime);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(TenantClaimTypes.TenantId, user.TenantId.ToString()),
            new(ClaimTypes.Role, user.Role),
        };
        claims.AddRange(Roles.PermissionsOf(user.Role).Select(p => new Claim(Permissions.ClaimType, p)));

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(_options.Key(), SecurityAlgorithms.HmacSha256),
        });

        return (token, expires);
    }
}
