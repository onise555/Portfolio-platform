using System.Runtime.CompilerServices;
using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Folio.Infrastructure.Outbox;

/// <summary>
/// Collects domain events from tracked aggregates and writes them as outbox rows during the
/// same <c>SaveChanges</c> call — so the event and the state change commit or fail together.
///
/// <para>ARCHITECTURE 18 §30. The events used to be cleared inside <c>SavingChanges</c>, before
/// the transaction committed. That was safe, but only by accident: it worked because the
/// <see cref="OutboxMessage"/> rows stayed in the change tracker, so a failed save left them
/// behind for the next one to write. Nothing said so, and nobody adding a second interceptor
/// would have known they were relying on it.</para>
///
/// <para>Now the two halves are where they claim to be. Collecting happens before the save,
/// because the rows have to join the same transaction. Clearing happens in <c>SavedChanges</c>,
/// because an aggregate should forget an event only once it is durably written — and if the save
/// fails, the rows this interceptor added are detached again while the events stay on their
/// aggregates, so the next attempt collects them exactly once rather than twice.</para>
/// </summary>
public sealed class OutboxSaveChangesInterceptor : SaveChangesInterceptor
{
    /// <summary>
    /// What this interceptor did to the context it is currently inside. Keyed by context, and held
    /// weakly, because the interceptor is a singleton while a <see cref="DbContext"/> is scoped: a
    /// plain field would let one request's pending events be cleared by another request's save.
    /// </summary>
    private readonly ConditionalWeakTable<DbContext, Pending> _pending = new();

    private sealed class Pending
    {
        public required List<IHasDomainEvents> Roots { get; init; }
        public required List<OutboxMessage> Rows { get; init; }
    }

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

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Committed(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Committed(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        RolledBack(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        RolledBack(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private void Collect(DbContext? context)
    {
        if (context is null) return;

        // A save beginning while a previous one is still pending would collect the same events
        // twice. SaveChanges is not re-entrant, so this should not happen - but the entry is
        // removed on both endings, so anything still here means the last save neither finished nor
        // failed, and collecting again would be the wrong repair.
        if (_pending.TryGetValue(context, out _)) return;

        var roots = context.ChangeTracker.Entries()
            .Select(e => e.Entity)
            .OfType<IHasDomainEvents>()
            .Where(r => r.DomainEvents.Count > 0)
            .ToList();

        if (roots.Count == 0) return;

        var rows = new List<OutboxMessage>();

        foreach (var root in roots)
        {
            foreach (var domainEvent in root.DomainEvents)
            {
                var row = new OutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    Type = domainEvent.GetType().Name,
                    Payload = Persistence.JsonStore.WriteObject(domainEvent),
                    OccurredAt = domainEvent.OccurredAt
                };

                context.Set<OutboxMessage>().Add(row);
                rows.Add(row);
            }
        }

        _pending.Add(context, new Pending { Roots = roots, Rows = rows });
    }

    /// <summary>Written and committed, so the aggregates can forget.</summary>
    private void Committed(DbContext? context)
    {
        if (context is null || !_pending.TryGetValue(context, out var pending)) return;

        foreach (var root in pending.Roots)
            root.ClearDomainEvents();

        _pending.Remove(context);
    }

    /// <summary>
    /// Nothing was written. The rows are detached so a retry does not insert them a second time,
    /// and the events stay on their aggregates so the retry still has something to collect.
    /// </summary>
    private void RolledBack(DbContext? context)
    {
        if (context is null || !_pending.TryGetValue(context, out var pending)) return;

        foreach (var row in pending.Rows)
            context.Entry(row).State = EntityState.Detached;

        _pending.Remove(context);
    }
}
