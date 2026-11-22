using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TenantGuard.Api.Data;
using TenantGuard.Api.Domain;

namespace TenantGuard.Tests.Data;

public sealed class AuditTrailTests : IAsyncLifetime, IDisposable
{
    private readonly TestDatabase _db = new();

    public Task InitializeAsync() => _db.SeedAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Creating_a_row_records_it_for_the_tenant_with_secrets_masked()
    {
        Guid id;
        await using (var a = _db.For(_db.TenantA))
        {
            var project = new Project { Name = "Audited", WebhookSecret = "do-not-log-me" };
            a.Projects.Add(project);
            await a.SaveChangesAsync();
            id = project.Id;
        }

        var entry = await AuditFor(_db.TenantA, id);

        Assert.Equal("Added", entry.Action);
        Assert.Equal(_db.TenantA, entry.TenantId);
        Assert.DoesNotContain("do-not-log-me", entry.Changes, StringComparison.Ordinal);
        Assert.Equal(AuditTrail.Masked, New(entry, nameof(Project.WebhookSecret)));
        Assert.Equal("Audited", New(entry, nameof(Project.Name)));
    }

    [Fact]
    public async Task An_update_records_only_what_changed()
    {
        Guid id;
        await using (var a = _db.For(_db.TenantA))
        {
            var project = await a.Projects.SingleAsync();
            project.Name = "Renamed";
            await a.SaveChangesAsync();
            id = project.Id;
        }

        var entry = await AuditFor(_db.TenantA, id, "Modified");
        var changes = Parse(entry);

        Assert.Equal(new[] { nameof(Project.Name) }, changes.Keys);
        Assert.Equal("Project A", changes[nameof(Project.Name)].GetProperty("Old").GetString());
        Assert.Equal("Renamed", changes[nameof(Project.Name)].GetProperty("New").GetString());
    }

    [Fact]
    public async Task Changing_a_secret_is_recorded_without_its_value()
    {
        Guid id;
        await using (var a = _db.For(_db.TenantA))
        {
            var project = await a.Projects.SingleAsync();
            project.WebhookSecret = "rotated-secret";
            await a.SaveChangesAsync();
            id = project.Id;
        }

        var entry = await AuditFor(_db.TenantA, id, "Modified");

        Assert.DoesNotContain("secret-A", entry.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain("rotated-secret", entry.Changes, StringComparison.Ordinal);
        Assert.Equal(AuditTrail.Masked, New(entry, nameof(Project.WebhookSecret)));
    }

    [Fact]
    public async Task A_failed_save_leaves_no_audit_row_behind()
    {
        int before;
        await using (var a = _db.For(_db.TenantA))
        {
            before = await a.AuditEntries.CountAsync();
            a.Projects.Add(new Project { Name = null! });
            await Assert.ThrowsAsync<DbUpdateException>(() => a.SaveChangesAsync());
        }

        await using var check = _db.For(_db.TenantA);
        Assert.Equal(before, await check.AuditEntries.CountAsync());
    }

    [Fact]
    public async Task A_tenant_cannot_read_another_tenants_audit_rows()
    {
        await using var b = _db.For(_db.TenantB);

        var tenants = await b.AuditEntries.Select(e => e.TenantId).Distinct().ToListAsync();

        Assert.Equal(new Guid?[] { _db.TenantB }, tenants);
    }

    private async Task<AuditEntry> AuditFor(Guid tenantId, Guid entityId, string action = "Added")
    {
        await using var context = _db.For(tenantId);
        return await context.AuditEntries.SingleAsync(e => e.EntityId == entityId.ToString() && e.Action == action);
    }

    private static Dictionary<string, JsonElement> Parse(AuditEntry entry) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(entry.Changes)!;

    private static string? New(AuditEntry entry, string property) => Parse(entry)[property].GetProperty("New").GetString();
}
