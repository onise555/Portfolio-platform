using Folio.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Stamps a fresh concurrency token on every modified aggregate. Combined with the shadow
/// property configured in <see cref="FolioDbContext.OnModelCreating"/>, a second writer who
/// loaded the same row gets a DbUpdateConcurrencyException instead of silently overwriting the
/// first — the classic "two admin tabs open" data loss.
/// Provider-neutral by design: SQL Server rowversion and SQLite behave the same way here.
/// </summary>
public sealed class ConcurrencyStampInterceptor : SaveChangesInterceptor
{
    public const string PropertyName = "ConcurrencyStamp";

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

    private static void Stamp(DbContext? context)
    {
        if (context is null) return;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is not IHasDomainEvents) continue;
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            if (entry.Metadata.FindProperty(PropertyName) is null) continue;

            entry.Property(PropertyName).CurrentValue = Guid.NewGuid();
        }
    }
}
