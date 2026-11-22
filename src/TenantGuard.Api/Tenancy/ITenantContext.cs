namespace TenantGuard.Api.Tenancy;

/// <summary>
/// The tenant the current operation runs for.
/// </summary>
/// <remarks>
/// For HTTP requests this comes from the signed access token and nothing else: never from a route value,
/// a query string or a request body, all of which the caller controls.
/// </remarks>
public interface ITenantContext
{
    Guid? TenantId { get; }

    Guid? UserId { get; }

    /// <summary>Ties log lines and audit rows from one request together.</summary>
    string? CorrelationId => null;

    Guid RequiredTenantId => TenantId ?? throw new TenantRequiredException();
}

public sealed class TenantRequiredException()
    : InvalidOperationException("This operation needs a tenant, and none is set for the current request.");
