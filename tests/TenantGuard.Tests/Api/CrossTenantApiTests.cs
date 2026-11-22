using System.Net;
using System.Net.Http.Json;
using TenantGuard.Api.Data;
using TenantGuard.Api.Endpoints;

namespace TenantGuard.Tests.Api;

/// <summary>Tries, through the HTTP API, every way one tenant might reach another tenant's data.</summary>
public sealed class CrossTenantApiTests : IDisposable
{
    private const string NorthwindAdmin = "admin@northwind.test";
    private const string ContosoAdmin = "admin@contoso.test";

    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Each_tenant_lists_only_its_own_projects()
    {
        var northwind = await _factory.SignedInAsync(NorthwindAdmin);
        var contoso = await _factory.SignedInAsync(ContosoAdmin);

        var northwindProjects = await northwind.GetFromJsonAsync<List<ProjectResponse>>("/projects");
        var contosoProjects = await contoso.GetFromJsonAsync<List<ProjectResponse>>("/projects");

        Assert.Equal(new[] { "Supplier portal", "Warehouse app" }, northwindProjects!.Select(p => p.Name));
        Assert.Equal(new[] { "Payroll" }, contosoProjects!.Select(p => p.Name));
    }

    [Fact]
    public async Task Another_tenants_project_cannot_be_read_changed_or_deleted_by_id()
    {
        var northwind = await _factory.SignedInAsync(NorthwindAdmin);
        var contoso = await _factory.SignedInAsync(ContosoAdmin);
        var payroll = (await contoso.GetFromJsonAsync<List<ProjectResponse>>("/projects"))!.Single();

        Assert.Equal(HttpStatusCode.NotFound, (await northwind.GetAsync($"/projects/{payroll.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await northwind.PutAsJsonAsync($"/projects/{payroll.Id}", new ProjectRequest("Taken over", null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await northwind.DeleteAsync($"/projects/{payroll.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await northwind.GetAsync($"/projects/{payroll.Id}/tasks")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await northwind.PostAsJsonAsync($"/projects/{payroll.Id}/tasks", new TaskRequest("Injected"))).StatusCode);

        var unchanged = await contoso.GetFromJsonAsync<ProjectResponse>($"/projects/{payroll.Id}");
        Assert.Equal("Payroll", unchanged!.Name);
        Assert.Equal(1, unchanged.OpenTasks);
    }

    [Fact]
    public async Task A_tenant_id_in_the_request_body_is_ignored()
    {
        var northwind = await _factory.SignedInAsync(NorthwindAdmin);
        var contoso = await _factory.SignedInAsync(ContosoAdmin);

        var response = await northwind.PostAsJsonAsync("/projects", new
        {
            name = "Planted",
            tenantId = DemoData.Contoso,
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains((await northwind.GetFromJsonAsync<List<ProjectResponse>>("/projects"))!, p => p.Name == "Planted");
        Assert.DoesNotContain((await contoso.GetFromJsonAsync<List<ProjectResponse>>("/projects"))!, p => p.Name == "Planted");
    }

    [Fact]
    public async Task Secrets_are_accepted_but_never_returned()
    {
        var northwind = await _factory.SignedInAsync(NorthwindAdmin);

        var created = await northwind.PostAsJsonAsync("/projects", new ProjectRequest("With secret", "s3cr3t-value"));
        var body = await created.Content.ReadAsStringAsync();
        var list = await northwind.GetStringAsync("/projects");
        var audit = await northwind.GetStringAsync("/audit");

        Assert.DoesNotContain("s3cr3t-value", body, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cr3t-value", list, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cr3t-value", audit, StringComparison.Ordinal);
    }
}
