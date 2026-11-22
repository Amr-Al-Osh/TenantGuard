using System.Data;
using System.Text.RegularExpressions;
using Dapper;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Api.Data;

/// <summary>
/// Raw SQL for tenant data. EF Core's query filters do not apply to Dapper, so every query here has to name the
/// tenant itself: the SQL must use <c>@TenantId</c>, and the value always comes from <see cref="ITenantContext"/>.
/// </summary>
/// <remarks>
/// This catches the easy mistake (a query that forgets the tenant) at the first run instead of in production.
/// It cannot prove the parameter is used in the right place, so reviews still read the WHERE clause.
/// </remarks>
public static partial class TenantDapper
{
    public const string ParameterName = "TenantId";

    public static Task<IEnumerable<T>> QueryForTenantAsync<T>(
        this IDbConnection connection, ITenantContext tenant, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        connection.QueryAsync<T>(Command(tenant, sql, parameters, cancellationToken));

    public static Task<T?> QuerySingleOrDefaultForTenantAsync<T>(
        this IDbConnection connection, ITenantContext tenant, string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        connection.QuerySingleOrDefaultAsync<T>(Command(tenant, sql, parameters, cancellationToken));

    private static CommandDefinition Command(ITenantContext tenant, string sql, object? parameters, CancellationToken cancellationToken)
    {
        if (!TenantParameter().IsMatch(sql))
        {
            throw new MissingTenantFilterException(sql);
        }

        if (NamesOf(parameters).Any(name => string.Equals(name, ParameterName, StringComparison.OrdinalIgnoreCase)))
        {
            // The caller must not choose the tenant; that is exactly what this class exists to prevent.
            throw new InvalidOperationException($"Do not pass @{ParameterName}; it is taken from the current tenant.");
        }

        var all = new DynamicParameters(parameters);
        all.Add(ParameterName, tenant.RequiredTenantId);
        return new CommandDefinition(sql, all, cancellationToken: cancellationToken);
    }

    // DynamicParameters only lists names added with Add(); a template object is expanded later, at execution,
    // so its property names have to be read here.
    private static IEnumerable<string> NamesOf(object? parameters) => parameters switch
    {
        null => [],
        DynamicParameters dynamic => dynamic.ParameterNames,
        IEnumerable<KeyValuePair<string, object?>> pairs => pairs.Select(p => p.Key),
        _ => parameters.GetType().GetProperties().Select(p => p.Name),
    };

    [GeneratedRegex(@"@TenantId\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TenantParameter();
}

public sealed class MissingTenantFilterException(string sql)
    : InvalidOperationException($"A tenant query must filter on @{TenantDapper.ParameterName}. SQL: {sql}");
