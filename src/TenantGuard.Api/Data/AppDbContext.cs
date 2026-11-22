using Microsoft.EntityFrameworkCore;
using TenantGuard.Api.Domain;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Api.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : DbContext(options)
{
    /// <summary>Name of the tenant query filter, for the rare query that has to look across tenants.</summary>
    public const string TenantFilter = "Tenant";

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<ProjectTask> ProjectTasks => Set<ProjectTask>();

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
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyTenantRules();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyTenantRules();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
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
