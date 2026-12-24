using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Security;

public sealed class AuditInterceptor(
    IHttpContextAccessor http, TimeProvider clock) : SaveChangesInterceptor
{
    private List<PendingAudit> _pending = [];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is ProductionDbContext db && _pending.Count == 0)
        {
            var actor = http.HttpContext?.User.FindFirst("sub")?.Value ?? "system";
            foreach (var entry in db.ChangeTracker.Entries())
            {
                if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted) ||
                    entry.Entity is AuditRecord || IsIdentityEntity(entry))
                {
                    continue;
                }

                _pending.Add(new PendingAudit(entry, entry.State.ToString(), actor, clock.GetUtcNow(),
                    entry.State == EntityState.Added ? null : Snapshot(entry.OriginalValues),
                    entry.Entity is OutputEntry output ? output.VoidReason ?? output.Reason : null));
            }
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        if (_pending.Count == 0 || eventData.Context is not ProductionDbContext db)
        {
            return result;
        }

        var pending = _pending;
        _pending = [];
        var records = new List<AuditRecord>(pending.Count);
        foreach (var change in pending)
        {
            var primaryKey = change.Entry.Metadata.FindPrimaryKey()!.Properties;
            var values = change.Entry.State == EntityState.Detached && change.Action == nameof(EntityState.Deleted)
                ? change.Entry.OriginalValues
                : change.Entry.CurrentValues;
            records.Add(new AuditRecord
            {
                Entity = change.Entry.Metadata.ClrType.Name,
                EntityId = string.Join("/", primaryKey.Select(key =>
                    Convert.ToString(values[key.Name], CultureInfo.InvariantCulture))),
                Action = change.Action,
                OldJson = change.OldJson,
                NewJson = change.Action == nameof(EntityState.Deleted) ? null : Snapshot(change.Entry.CurrentValues),
                UserId = change.Actor,
                At = change.At,
                Reason = change.Reason
            });
        }

        db.AuditRecords.AddRange(records);
        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _pending = [];
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _pending = [];
        return base.SaveChangesCanceledAsync(eventData, cancellationToken);
    }

    private static bool IsIdentityEntity(EntityEntry entry) =>
        entry.Entity is AppUser ||
        entry.Metadata.ClrType.Namespace == "Microsoft.AspNetCore.Identity";

    private static string Snapshot(PropertyValues values) =>
        JsonSerializer.Serialize(values.Properties.ToDictionary(property => property.Name, property => values[property.Name]));

    private sealed record PendingAudit(EntityEntry Entry, string Action, string Actor, DateTimeOffset At,
        string? OldJson, string? Reason);
}
