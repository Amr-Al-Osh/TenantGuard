using System.Security.Claims;

namespace TenantGuard.Api.Tenancy;

public static class TenantClaimTypes
{
    public const string TenantId = "tenant_id";
}

/// <summary>Reads the tenant and user from the authenticated principal of the current request.</summary>
public sealed class ClaimsTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    public Guid? TenantId => Read(TenantClaimTypes.TenantId);

    public Guid? UserId => Read(ClaimTypes.NameIdentifier);

    public string? CorrelationId => accessor.HttpContext?.TraceIdentifier;

    private Guid? Read(string type)
    {
        var principal = accessor.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        return Guid.TryParse(principal.FindFirstValue(type), out var value) ? value : null;
    }
}

/// <summary>
/// A fixed tenant, for background jobs and tests that act for one tenant outside an HTTP request.
/// </summary>
public sealed class FixedTenantContext(Guid? tenantId, Guid? userId = null) : ITenantContext
{
    public Guid? TenantId { get; } = tenantId;

    public Guid? UserId { get; } = userId;
}
