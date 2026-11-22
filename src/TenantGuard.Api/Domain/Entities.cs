namespace TenantGuard.Api.Domain;

/// <summary>
/// A root entity that belongs to one tenant. Only roots carry <c>TenantId</c>; children are isolated through
/// their parent, so the tenant can never disagree between a parent and its children.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

public sealed class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required string Name { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class Project : ITenantOwned
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TenantId { get; set; }

    public required string Name { get; set; }

    /// <summary>Signs outgoing webhook calls. Never returned by the API and masked in the audit log.</summary>
    [Sensitive]
    public string? WebhookSecret { get; set; }

    public List<ProjectTask> Tasks { get; } = [];
}

/// <summary>A child of <see cref="Project"/>. It has no TenantId of its own.</summary>
public sealed class ProjectTask
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }

    public Project Project { get; set; } = null!;

    public required string Title { get; set; }

    public bool IsDone { get; set; }
}

/// <summary>Marks a property whose value must never be written to logs or the audit trail.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SensitiveAttribute : Attribute;
