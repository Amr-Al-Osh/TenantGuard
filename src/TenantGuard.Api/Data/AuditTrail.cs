using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using TenantGuard.Api.Domain;
using TenantGuard.Api.Tenancy;

namespace TenantGuard.Api.Data;

/// <summary>
/// Builds audit rows from the change tracker just before SaveChanges, so they are committed (or rolled back)
/// together with the change they describe.
/// </summary>
public static class AuditTrail
{
    public const string Masked = "***";
    private const int MaxValueLength = 1000;

    public static List<AuditEntry> Collect(ChangeTracker tracker, ITenantContext context, TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        var entries = new List<AuditEntry>();

        // Refresh tokens change on every refresh and hold nothing worth auditing beyond their hash.
        foreach (var entry in tracker.Entries())
        {
            if (entry.Entity is AuditEntry or RefreshToken || entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var changes = Changes(entry);
            if (entry.State == EntityState.Modified && changes.Count == 0)
            {
                continue;
            }

            entries.Add(new AuditEntry
            {
                TenantId = TenantOf(entry) ?? context.TenantId,
                UserId = context.UserId,
                Entity = entry.Metadata.ClrType.Name,
                EntityId = string.Join(",", entry.Metadata.FindPrimaryKey()!.Properties.Select(p => entry.Property(p.Name).CurrentValue)),
                Action = entry.State.ToString(),
                Changes = JsonSerializer.Serialize(changes),
                CorrelationId = context.CorrelationId,
                OccurredAt = now,
            });
        }

        return entries;
    }

    private static Dictionary<string, Change> Changes(EntityEntry entry)
    {
        var changes = new Dictionary<string, Change>();
        foreach (var property in entry.Properties)
        {
            var include = entry.State switch
            {
                EntityState.Added => property.CurrentValue is not null,
                EntityState.Deleted => true,
                _ => property.IsModified && !Equals(property.OriginalValue, property.CurrentValue),
            };
            if (!include)
            {
                continue;
            }

            var sensitive = property.Metadata.PropertyInfo?.GetCustomAttribute<SensitiveAttribute>() is not null;
            changes[property.Metadata.Name] = new Change(
                entry.State == EntityState.Added ? null : Format(property.OriginalValue, sensitive),
                entry.State == EntityState.Deleted ? null : Format(property.CurrentValue, sensitive));
        }

        return changes;
    }

    // The secret's value is never stored, but the row still shows that it changed.
    private static string? Format(object? value, bool sensitive)
    {
        if (value is null)
        {
            return null;
        }

        if (sensitive)
        {
            return Masked;
        }

        var text = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        return text.Length > MaxValueLength ? text[..MaxValueLength] : text;
    }

    private static Guid? TenantOf(EntityEntry entry) => entry.Entity switch
    {
        Tenant tenant => tenant.Id,
        User user => user.TenantId,
        ITenantOwned owned => owned.TenantId,
        ProjectTask task => task.Project?.TenantId,
        _ => null,
    };

    private sealed record Change(string? Old, string? New);
}
