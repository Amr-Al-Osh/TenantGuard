using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TenantGuard.Api.Data;
using TenantGuard.Api.Domain;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Tests.Data;

/// <summary>
/// One in-memory SQLite database shared by several contexts, each acting for a different tenant.
/// SQLite keeps the real relational behavior (SQL translation, constraints) without a server.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDatabase()
    {
        _connection.Open();
        using var context = For(null);
        context.Database.EnsureCreated();
    }

    public Guid TenantA { get; } = Guid.NewGuid();

    public Guid TenantB { get; } = Guid.NewGuid();

    public AppDbContext For(Guid? tenantId) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, new FixedTenantContext(tenantId));

    /// <summary>Two tenants, each with one project holding two tasks.</summary>
    public async Task SeedAsync()
    {
        await using (var platform = For(null))
        {
            platform.Tenants.AddRange(new Tenant { Id = TenantA, Name = "Tenant A" }, new Tenant { Id = TenantB, Name = "Tenant B" });
            await platform.SaveChangesAsync();
        }

        foreach (var (tenantId, name) in new[] { (TenantA, "A"), (TenantB, "B") })
        {
            await using var context = For(tenantId);
            var project = new Project { Name = $"Project {name}", WebhookSecret = $"secret-{name}" };
            project.Tasks.Add(new ProjectTask { Title = $"{name}-1" });
            project.Tasks.Add(new ProjectTask { Title = $"{name}-2" });
            context.Projects.Add(project);
            await context.SaveChangesAsync();
        }
    }

    public void Dispose() => _connection.Dispose();
}
