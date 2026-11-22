using Microsoft.EntityFrameworkCore;
using TenantGuard.Api.Data;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Tests.Data;

public sealed class TenantDapperTests : IAsyncLifetime, IDisposable
{
    private readonly TestDatabase _db = new();

    public Task InitializeAsync() => _db.SeedAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_query_that_filters_on_the_tenant_returns_only_that_tenants_rows()
    {
        await using var context = _db.For(_db.TenantA);

        var names = await context.Database.GetDbConnection().QueryForTenantAsync<string>(
            new FixedTenantContext(_db.TenantA),
            "SELECT Name FROM Projects WHERE TenantId = @TenantId");

        Assert.Equal(new[] { "Project A" }, names);
    }

    [Fact]
    public async Task A_join_through_the_parent_stays_inside_the_tenant()
    {
        await using var context = _db.For(_db.TenantB);

        var titles = await context.Database.GetDbConnection().QueryForTenantAsync<string>(
            new FixedTenantContext(_db.TenantB),
            """
            SELECT t.Title
            FROM ProjectTasks t
            JOIN Projects p ON p.Id = t.ProjectId
            WHERE p.TenantId = @TenantId
            ORDER BY t.Title
            """);

        Assert.Equal(new[] { "B-1", "B-2" }, titles);
    }

    [Fact]
    public async Task A_query_without_the_tenant_parameter_is_refused_before_it_runs()
    {
        await using var context = _db.For(_db.TenantA);

        await Assert.ThrowsAsync<MissingTenantFilterException>(() =>
            context.Database.GetDbConnection().QueryForTenantAsync<string>(new FixedTenantContext(_db.TenantA), "SELECT Name FROM Projects"));
    }

    [Fact]
    public async Task The_caller_cannot_supply_its_own_tenant()
    {
        await using var context = _db.For(_db.TenantA);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Database.GetDbConnection().QueryForTenantAsync<string>(
                new FixedTenantContext(_db.TenantA),
                "SELECT Name FROM Projects WHERE TenantId = @TenantId",
                new { TenantId = _db.TenantB }));
    }

    [Fact]
    public async Task Without_a_tenant_nothing_runs()
    {
        await using var context = _db.For(null);

        await Assert.ThrowsAsync<TenantRequiredException>(() =>
            context.Database.GetDbConnection().QueryForTenantAsync<string>(
                new FixedTenantContext(null),
                "SELECT Name FROM Projects WHERE TenantId = @TenantId"));
    }
}
