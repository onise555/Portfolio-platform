using Folio.Application.Abstractions;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Outbox;

/// <summary>
/// Puts one outbox message back in front of the dispatcher.
///
/// <para>Written as conditional UPDATEs rather than load-edit-save, for the reason the dispatcher
/// claims rows that way: it is running while this is, and a row it delivers between this reading
/// the state and writing it must not be put back in the queue. The WHERE repeats the state that
/// was read, so a row that moved in between matches nothing, and the state is read again.</para>
/// </summary>
public sealed class OutboxRetry : IOutboxRetry
{
    private readonly FolioDbContext _db;

    public OutboxRetry(FolioDbContext db) => _db = db;

    public async Task<OutboxRetryOutcome> Retry(Guid messageId, CancellationToken ct)
    {
        // Twice at most. A row can change state once under the dispatcher - delivered, parked or
        // rescheduled - and the second read sees where it settled; looping beyond that would only
        // be chasing a dispatcher that is retrying it already.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var row = await _db.Outbox.AsNoTracking()
                .Where(m => m.MessageId == messageId)
                .Select(m => new { m.ProcessedAt, m.ParkedAt, Cleared = m.Payload == string.Empty })
                .FirstOrDefaultAsync(ct);

            if (row is null) return OutboxRetryOutcome.NotFound;
            if (row.ProcessedAt is not null) return OutboxRetryOutcome.AlreadyProcessed;

            if (row.ParkedAt is not null)
            {
                if (row.Cleared) return OutboxRetryOutcome.Redacted;

                // Attempts back to zero, so the message gets the whole retry budget again rather
                // than the one attempt left over from the outage that parked it.
                //
                // LastError is kept. It is the only record of why the message stopped, and the
                // person releasing it may still be checking that the cause is gone; the dispatcher
                // clears it on delivery and overwrites it on the next failure, so it never
                // outlives the next attempt either way.
                var released = await _db.Outbox
                    .Where(m => m.MessageId == messageId && m.ProcessedAt == null && m.ParkedAt != null)
                    .ExecuteUpdateAsync(set => set
                        .SetProperty(m => m.ParkedAt, (DateTimeOffset?)null)
                        .SetProperty(m => m.Attempts, 0)
                        .SetProperty(m => m.NextAttemptAt, (DateTimeOffset?)null), ct);

                if (released > 0) return OutboxRetryOutcome.Released;
                continue;
            }

            // Pending and waiting out a backoff: due now instead. Attempts are left alone, because
            // the message has not failed less for being asked to hurry, and a claim is left alone
            // because a dispatcher holding one is delivering it at this moment.
            var due = await _db.Outbox
                .Where(m => m.MessageId == messageId && m.ProcessedAt == null && m.ParkedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.NextAttemptAt, (DateTimeOffset?)null), ct);

            if (due > 0) return OutboxRetryOutcome.MadeDue;
        }

        // Moved twice under us: whatever it is doing, it is not waiting for a person.
        return OutboxRetryOutcome.AlreadyProcessed;
    }
}
