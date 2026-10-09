using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Folio.Infrastructure.Audit;

/// <summary>
/// Every change to an aggregate, as it is saved: who, what, which fields - never the values.
///
/// <para>Except a visitor's session. It is analytics written by the public site on every
/// beacon - the page someone is reading, how long - not a change anyone made, and kept it
/// filled the Activity screen with "Visit · last seen at, path" until the edits it exists for
/// could not be found.</para>
/// </summary>
public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _clock;

    /// <summary>
    /// The clock is injected like everywhere else. Reading DateTimeOffset.UtcNow directly made
    /// this one of two places the whole codebase could not move time in - so an audit entry could
    /// not be written at a controlled instant, and a test that needed one had to accept whatever
    /// the machine said.
    /// </summary>
    public AuditSaveChangesInterceptor(ICurrentUser currentUser, IDateTimeProvider clock)
    {
        _currentUser = currentUser;
        _clock = clock;
    }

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
            .Where(e => e.Entity is IHasDomainEvents and not Domain.Visits.VisitSession
                        && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => new AuditEntry
            {
                ActorId = _currentUser.UserId,
                Action = e.State.ToString(),
                EntityType = e.Entity.GetType().Name,
                EntityId = e.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey())?.CurrentValue?.ToString()
                           ?? string.Empty,
                // Concurrency tokens are excluded, and by metadata rather than by name: the
                // stamp changes on every single write by construction, so listing it says nothing
                // about what the write was for. Every modified row began "ConcurrencyStamp, ..."
                // and an audit log is read by somebody under time pressure looking for the part
                // that is not on every other row.
                ChangedProperties = e.State == EntityState.Modified
                    ? string.Join(", ", e.Properties
                        .Where(p => p.IsModified && !p.Metadata.IsConcurrencyToken)
                        .Select(p => p.Metadata.Name))
                    : null,
                At = _clock.UtcNow
            })
            .ToList();

        if (tracked.Count > 0) context.Set<AuditEntry>().AddRange(tracked);
    }
}
