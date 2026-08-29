using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Folio.Infrastructure.Audit;

public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    private readonly ICurrentUser _currentUser;

    public AuditSaveChangesInterceptor(ICurrentUser currentUser) => _currentUser = currentUser;

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        Record(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Record(DbContext? context)
    {
        if (context is null) return;

        var tracked = context.ChangeTracker.Entries()
            .Where(e => e.Entity is IHasDomainEvents
                        && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => new AuditEntry
            {
                ActorId = _currentUser.UserId,
                Action = e.State.ToString(),
                EntityType = e.Entity.GetType().Name,
                EntityId = e.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey())?.CurrentValue?.ToString()
                           ?? string.Empty,
                ChangedProperties = e.State == EntityState.Modified
                    ? string.Join(", ", e.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name))
                    : null,
                At = DateTimeOffset.UtcNow
            })
            .ToList();

        if (tracked.Count > 0) context.Set<AuditEntry>().AddRange(tracked);
    }
}
