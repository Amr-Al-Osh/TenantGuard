using Microsoft.EntityFrameworkCore;
using TenantGuard.Api.Domain;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant, TimeProvider? clock = null)
    : DbContext(options)
{
    /// <summary>Name of the tenant query filter, for the rare query that has to look across tenants.</summary>
    public const string TenantFilter = "Tenant";

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<ProjectTask> ProjectTasks => Set<ProjectTask>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    // EF Core parameterizes this per query, so one compiled model serves every tenant. With no tenant the filter
    // compares against null and matches nothing: a missing tenant fails closed, not open.
    private Guid? CurrentTenantId => tenant.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>(e =>
        {
            e.Property(t => t.Name).HasMaxLength(200);
        });

        modelBuilder.Entity<Project>(e =>
        {
            e.HasIndex(p => p.TenantId);
            e.Property(p => p.Name).HasMaxLength(200);
            e.Property(p => p.WebhookSecret).HasMaxLength(200);
            e.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(TenantFilter, p => p.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ProjectTask>(e =>
        {
            e.Property(t => t.Title).HasMaxLength(300);
            e.HasOne(t => t.Project).WithMany(p => p.Tasks).HasForeignKey(t => t.ProjectId).OnDelete(DeleteBehavior.Cascade);
            // A child is isolated through its parent rather than a duplicated TenantId column.
            e.HasQueryFilter(TenantFilter, t => t.Project.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(u => u.NormalizedEmail).IsUnique();
            e.Property(u => u.Email).HasMaxLength(256);
            e.Property(u => u.NormalizedEmail).HasMaxLength(256);
            e.Property(u => u.Role).HasMaxLength(50);
            e.HasOne<Tenant>().WithMany().HasForeignKey(u => u.TenantId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(TenantFilter, u => u.TenantId == CurrentTenantId);
        });

        // Looked up by hash before any tenant is known, so no tenant filter; the user it points to is what counts.
        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.HasIndex(t => t.FamilyId);
            e.Property(t => t.TokenHash).HasMaxLength(64);
            e.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditEntry>(e =>
        {
            e.HasIndex(a => new { a.TenantId, a.OccurredAt });
            e.Property(a => a.Entity).HasMaxLength(100);
            e.Property(a => a.EntityId).HasMaxLength(100);
            e.Property(a => a.Action).HasMaxLength(20);
            e.Property(a => a.CorrelationId).HasMaxLength(100);
            e.HasQueryFilter(TenantFilter, a => a.TenantId == CurrentTenantId);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        BeforeSave();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        BeforeSave();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // SaveChanges runs in one transaction, so the audit rows added here commit or roll back with the change.
    private void BeforeSave()
    {
        ApplyTenantRules();
        AuditEntries.AddRange(AuditTrail.Collect(ChangeTracker, tenant, clock ?? TimeProvider.System));
    }

    /// <summary>
    /// New tenant-owned rows get the current tenant; an existing row can never move to another tenant.
    /// </summary>
    private void ApplyTenantRules()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    var current = tenant.RequiredTenantId;
                    if (entry.Entity.TenantId != Guid.Empty && entry.Entity.TenantId != current)
                    {
                        throw new CrossTenantWriteException(entry.Metadata.ClrType.Name);
                    }

                    entry.Entity.TenantId = current;
                    break;

                case EntityState.Modified or EntityState.Deleted:
                    var property = entry.Property(e => e.TenantId);
                    if (property.IsModified || property.OriginalValue != tenant.RequiredTenantId)
                    {
                        throw new CrossTenantWriteException(entry.Metadata.ClrType.Name);
                    }

                    break;
            }
        }
    }
}

public sealed class CrossTenantWriteException(string entity)
    : InvalidOperationException($"Refused to write a {entity} that belongs to another tenant.");
