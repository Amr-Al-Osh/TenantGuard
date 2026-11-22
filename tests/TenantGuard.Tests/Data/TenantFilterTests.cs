using Microsoft.EntityFrameworkCore;
using TenantGuard.Api.Data;
using TenantGuard.Api.Domain;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Tests.Data;

public sealed class TenantFilterTests : IAsyncLifetime, IDisposable
{
    private readonly TestDatabase _db = new();

    public Task InitializeAsync() => _db.SeedAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Each_tenant_sees_only_its_own_projects()
    {
        await using var a = _db.For(_db.TenantA);
        await using var b = _db.For(_db.TenantB);

        Assert.Equal(new[] { "Project A" }, await a.Projects.Select(p => p.Name).ToListAsync());
        Assert.Equal(new[] { "Project B" }, await b.Projects.Select(p => p.Name).ToListAsync());
    }

    [Fact]
    public async Task Child_rows_are_isolated_through_their_parent()
    {
        await using var a = _db.For(_db.TenantA);

        var titles = await a.ProjectTasks.OrderBy(t => t.Title).Select(t => t.Title).ToListAsync();

        Assert.Equal(new[] { "A-1", "A-2" }, titles);
    }

    [Fact]
    public async Task Looking_up_another_tenants_row_by_id_finds_nothing()
    {
        Guid projectOfB;
        await using (var b = _db.For(_db.TenantB))
        {
            projectOfB = await b.Projects.Select(p => p.Id).SingleAsync();
        }

        await using var a = _db.For(_db.TenantA);

        Assert.Null(await a.Projects.FirstOrDefaultAsync(p => p.Id == projectOfB));
        Assert.Empty(await a.ProjectTasks.Where(t => t.ProjectId == projectOfB).ToListAsync());
    }

    [Fact]
    public async Task Without_a_tenant_nothing_is_visible()
    {
        await using var anonymous = _db.For(null);

        Assert.Empty(await anonymous.Projects.ToListAsync());
        Assert.Empty(await anonymous.ProjectTasks.ToListAsync());
    }

    [Fact]
    public async Task Cross_tenant_reads_must_name_the_filter_explicitly()
    {
        await using var platform = _db.For(null);

        var all = await platform.Projects.IgnoreQueryFilters([AppDbContext.TenantFilter]).CountAsync();

        Assert.Equal(2, all);
    }

    [Fact]
    public async Task New_rows_get_the_current_tenant()
    {
        await using (var a = _db.For(_db.TenantA))
        {
            a.Projects.Add(new Project { Name = "Created by A" });
            await a.SaveChangesAsync();
        }

        await using var platform = _db.For(null);
        var created = await platform.Projects.IgnoreQueryFilters([AppDbContext.TenantFilter]).SingleAsync(p => p.Name == "Created by A");

        Assert.Equal(_db.TenantA, created.TenantId);
    }

    [Fact]
    public async Task Adding_a_row_for_another_tenant_is_refused()
    {
        await using var a = _db.For(_db.TenantA);
        a.Projects.Add(new Project { Name = "Smuggled", TenantId = _db.TenantB });

        await Assert.ThrowsAsync<CrossTenantWriteException>(() => a.SaveChangesAsync());
    }

    [Fact]
    public async Task Moving_a_row_to_another_tenant_is_refused()
    {
        await using var a = _db.For(_db.TenantA);
        var project = await a.Projects.SingleAsync();
        project.TenantId = _db.TenantB;

        await Assert.ThrowsAsync<CrossTenantWriteException>(() => a.SaveChangesAsync());
    }

    [Fact]
    public async Task Writing_without_a_tenant_is_refused()
    {
        await using var anonymous = _db.For(null);
        anonymous.Projects.Add(new Project { Name = "Orphan" });

        await Assert.ThrowsAsync<TenantRequiredException>(() => anonymous.SaveChangesAsync());
    }
}
