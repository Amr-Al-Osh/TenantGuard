namespace TenantGuard.Api.Domain;

/// <summary>One audited change to a business entity, written in the same transaction as the change itself.</summary>
public sealed class AuditEntry
{
    public long Id { get; set; }

    /// <summary>Null for platform-level actions that belong to no tenant.</summary>
    public Guid? TenantId { get; set; }

    public Guid? UserId { get; set; }

    public required string Entity { get; set; }

    public required string EntityId { get; set; }

    public required string Action { get; set; }

    /// <summary>JSON object of property name to <c>{ "old": ..., "new": ... }</c>. Sensitive values are masked.</summary>
    public required string Changes { get; set; }

    public string? CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }
}
