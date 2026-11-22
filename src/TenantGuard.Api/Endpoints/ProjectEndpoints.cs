using Microsoft.EntityFrameworkCore;
using TenantGuard.Api.Auth;
using TenantGuard.Api.Data;
using TenantGuard.Api.Domain;

namespace TenantGuard.Api.Endpoints;

// Requests and responses never carry a TenantId: the tenant comes from the token. A tenantId sent in a body
// has nowhere to bind to, and the secret is accepted on write but never returned.
public sealed record ProjectRequest(string Name, string? WebhookSecret);

public sealed record ProjectResponse(Guid Id, string Name, int OpenTasks);

public sealed record TaskRequest(string Title);

public sealed record TaskResponse(Guid Id, string Title, bool IsDone);

public static class ProjectEndpoints
{
    public static IEndpointRouteBuilder MapProjects(this IEndpointRouteBuilder app)
    {
        var projects = app.MapGroup("/projects").WithTags("Projects");

        projects.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
                await db.Projects
                    .OrderBy(p => p.Name)
                    .Select(p => new ProjectResponse(p.Id, p.Name, p.Tasks.Count(t => !t.IsDone)))
                    .ToListAsync(ct))
            .RequireAuthorization(Permissions.ProjectsRead);

        // Another tenant's id is indistinguishable from an id that does not exist: both are 404.
        projects.MapGet("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
                await db.Projects
                    .Where(p => p.Id == id)
                    .Select(p => new ProjectResponse(p.Id, p.Name, p.Tasks.Count(t => !t.IsDone)))
                    .SingleOrDefaultAsync(ct) is { } project
                    ? Results.Ok(project)
                    : Results.NotFound())
            .RequireAuthorization(Permissions.ProjectsRead);

        projects.MapPost("/", async (ProjectRequest request, AppDbContext db, CancellationToken ct) =>
            {
                if (Validate(request) is { } problem)
                {
                    return problem;
                }

                var project = new Project { Name = request.Name.Trim(), WebhookSecret = request.WebhookSecret };
                db.Projects.Add(project);
                await db.SaveChangesAsync(ct);
                return Results.Created($"/projects/{project.Id}", new ProjectResponse(project.Id, project.Name, 0));
            })
            .RequireAuthorization(Permissions.ProjectsWrite);

        projects.MapPut("/{id:guid}", async (Guid id, ProjectRequest request, AppDbContext db, CancellationToken ct) =>
            {
                if (Validate(request) is { } problem)
                {
                    return problem;
                }

                var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct);
                if (project is null)
                {
                    return Results.NotFound();
                }

                project.Name = request.Name.Trim();
                if (request.WebhookSecret is not null)
                {
                    project.WebhookSecret = request.WebhookSecret;
                }

                await db.SaveChangesAsync(ct);
                return Results.NoContent();
            })
            .RequireAuthorization(Permissions.ProjectsWrite);

        projects.MapDelete("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
            {
                var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct);
                if (project is null)
                {
                    return Results.NotFound();
                }

                db.Projects.Remove(project);
                await db.SaveChangesAsync(ct);
                return Results.NoContent();
            })
            .RequireAuthorization(Permissions.ProjectsDelete);

        projects.MapGet("/{id:guid}/tasks", async (Guid id, AppDbContext db, CancellationToken ct) =>
                await db.Projects.AnyAsync(p => p.Id == id, ct)
                    ? Results.Ok(await db.ProjectTasks
                        .Where(t => t.ProjectId == id)
                        .OrderBy(t => t.Title)
                        .Select(t => new TaskResponse(t.Id, t.Title, t.IsDone))
                        .ToListAsync(ct))
                    : Results.NotFound())
            .RequireAuthorization(Permissions.ProjectsRead);

        projects.MapPost("/{id:guid}/tasks", async (Guid id, TaskRequest request, AppDbContext db, CancellationToken ct) =>
            {
                if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 300)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["title"] = ["Title is required, up to 300 characters."] });
                }

                // Checking the parent through the filtered set is what stops a task being added to another
                // tenant's project: the child has no TenantId of its own to check.
                if (!await db.Projects.AnyAsync(p => p.Id == id, ct))
                {
                    return Results.NotFound();
                }

                var task = new ProjectTask { ProjectId = id, Title = request.Title.Trim() };
                db.ProjectTasks.Add(task);
                await db.SaveChangesAsync(ct);
                return Results.Created($"/projects/{id}/tasks/{task.Id}", new TaskResponse(task.Id, task.Title, task.IsDone));
            })
            .RequireAuthorization(Permissions.ProjectsWrite);

        app.MapGet("/audit", async (AppDbContext db, CancellationToken ct) =>
                await db.AuditEntries
                    .OrderByDescending(a => a.Id)
                    .Take(100)
                    .Select(a => new { a.Entity, a.EntityId, a.Action, a.Changes, a.UserId, a.CorrelationId, a.OccurredAt })
                    .ToListAsync(ct))
            .WithTags("Audit")
            .RequireAuthorization(Permissions.AuditRead);

        return app;
    }

    private static IResult? Validate(ProjectRequest request) =>
        string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200
            ? Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required, up to 200 characters."] })
            : null;
}
