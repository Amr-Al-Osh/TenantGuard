namespace TenantGuard.Api.Auth;

/// <summary>
/// The permission catalog. Permissions live in code, roles map to them, and every endpoint names the permission
/// it needs. "Signed in" alone is never enough to touch tenant data.
/// </summary>
public static class Permissions
{
    public const string ClaimType = "permission";

    public const string ProjectsRead = "projects.read";
    public const string ProjectsWrite = "projects.write";
    public const string ProjectsDelete = "projects.delete";
    public const string AuditRead = "audit.read";

    public static IReadOnlyList<string> All { get; } = [ProjectsRead, ProjectsWrite, ProjectsDelete, AuditRead];
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string Member = "Member";
    public const string Viewer = "Viewer";

    private static readonly Dictionary<string, string[]> Grants = new(StringComparer.Ordinal)
    {
        [Admin] = [.. Permissions.All],
        [Member] = [Permissions.ProjectsRead, Permissions.ProjectsWrite],
        [Viewer] = [Permissions.ProjectsRead],
    };

    /// <summary>An unknown role gets nothing.</summary>
    public static IReadOnlyList<string> PermissionsOf(string role) => Grants.TryGetValue(role, out var granted) ? granted : [];
}
