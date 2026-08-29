using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Folio.Infrastructure.Outbox;

/// <summary>
/// Collects domain events from tracked aggregates and writes them as outbox rows during the
/// same <c>SaveChanges</c> call — so the event and the state change commit or fail together.
/// </summary>
public sealed class OutboxSaveChangesInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void Collect(DbContext? context)
    {
        if (context is null) return;

        var roots = context.ChangeTracker.Entries()
            .Select(e => e.Entity)
            .OfType<IHasDomainEvents>()
            .Where(r => r.DomainEvents.Count > 0)
            .ToList();

        foreach (var root in roots)
        {
            foreach (var domainEvent in root.DomainEvents)
            {
                context.Set<OutboxMessage>().Add(new OutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    Type = domainEvent.GetType().Name,
                    Payload = Persistence.JsonStore.WriteObject(domainEvent),
                    OccurredAt = domainEvent.OccurredAt
                });
            }

            root.ClearDomainEvents();
        }
    }
}
