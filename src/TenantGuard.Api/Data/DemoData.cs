using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TenantGuard.Api.Auth;
using TenantGuard.Api.Domain;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Api.Data;

/// <summary>Two tenants with a few users and projects, so the API can be tried right after cloning.</summary>
public static class DemoData
{
    public const string Password = "Demo-Passw0rd!";

    public static readonly Guid Northwind = Guid.Parse("8f3c1e9a-2b7d-4c55-9e0a-1d2f3a4b5c6d");
    public static readonly Guid Contoso = Guid.Parse("1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d");

    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var options = services.GetRequiredService<DbContextOptions<AppDbContext>>();
        var hasher = services.GetRequiredService<IPasswordHasher<User>>();

        await using (var platform = new AppDbContext(options, new FixedTenantContext(null)))
        {
            if (await platform.Tenants.AnyAsync(cancellationToken))
            {
                return;
            }

            platform.Tenants.AddRange(new Tenant { Id = Northwind, Name = "Northwind" }, new Tenant { Id = Contoso, Name = "Contoso" });
            platform.Users.AddRange(
                NewUser(hasher, Northwind, "admin@northwind.test", Roles.Admin),
                NewUser(hasher, Northwind, "viewer@northwind.test", Roles.Viewer),
                NewUser(hasher, Contoso, "admin@contoso.test", Roles.Admin));
            await platform.SaveChangesAsync(cancellationToken);
        }

        foreach (var (tenantId, names) in new[] { (Northwind, new[] { "Warehouse app", "Supplier portal" }), (Contoso, new[] { "Payroll" }) })
        {
            await using var context = new AppDbContext(options, new FixedTenantContext(tenantId));
            foreach (var name in names)
            {
                var project = new Project { Name = name, WebhookSecret = Convert.ToHexString(Guid.NewGuid().ToByteArray()) };
                project.Tasks.Add(new ProjectTask { Title = "Set up the database" });
                project.Tasks.Add(new ProjectTask { Title = "First release", IsDone = true });
                context.Projects.Add(project);
            }

            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private static User NewUser(IPasswordHasher<User> hasher, Guid tenantId, string email, string role)
    {
        var user = new User { TenantId = tenantId, Email = email, Role = role };
        user.PasswordHash = hasher.HashPassword(user, Password);
        return user;
    }
}
