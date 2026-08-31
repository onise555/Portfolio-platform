using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Stamps every aggregate with when it was created and when it last changed.
///
/// <para>Shadow properties, added centrally in <c>OnModelCreating</c> beside the concurrency
/// stamp, for the same reason: a timestamp declared on each aggregate is a timestamp the
/// fourteenth aggregate forgets, and the one that forgot is the one somebody needs when they are
/// trying to work out what happened. Neither belongs in the domain - no invariant depends on
/// them, and a domain type that carried them would invite a rule that did.</para>
///
/// <para><c>UpdatedAt</c> moves only when EF says the row actually changed. An interceptor that
/// stamped every save would make the field mean "when was this last written back", which is a
/// different and much less useful thing: it would move on a no-op edit and turn the audit log
/// into a record of when somebody opened the editor.</para>
/// </summary>
public sealed class TimestampInterceptor : SaveChangesInterceptor
{
    public const string CreatedAt = "CreatedAtUtc";
    public const string UpdatedAt = "UpdatedAtUtc";

    private readonly IDateTimeProvider _clock;

    public TimestampInterceptor(IDateTimeProvider clock) => _clock = clock;

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Stamp(DbContext? context)
    {
        if (context is null) return;

        var now = _clock.UtcNow;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is not IHasDomainEvents) continue;
            if (entry.Metadata.FindProperty(CreatedAt) is null) continue;

            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Property(CreatedAt).CurrentValue = now;
                    entry.Property(UpdatedAt).CurrentValue = now;
                    break;

                case EntityState.Modified:
                    entry.Property(UpdatedAt).CurrentValue = now;

                    // CreatedAt is set once. Marking it unmodified stops a full-graph update from
                    // rewriting it with whatever the tracker happened to load, which is how these
                    // fields quietly become "both equal to the last save".
                    entry.Property(CreatedAt).IsModified = false;
                    break;
            }
        }
    }
}
