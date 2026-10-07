using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Outbox;

public sealed class OutboxReader : IOutboxReader
{
    private readonly FolioDbContext _db;

    public OutboxReader(FolioDbContext db) => _db = db;

    public async Task<Page<OutboxMessageDto>> List(OutboxView view, PageRequest page, CancellationToken ct)
    {
        var query = _db.Outbox.AsNoTracking().AsQueryable();
        // Pending excludes parked, which is the correction. A message that has given up is not
        // waiting for anything, and listing it as though it were is how a permanent failure hides
        // among the new arrivals.
        query = view switch
        {
            OutboxView.Pending => query.Where(m => m.ProcessedAt == null && m.ParkedAt == null),
            OutboxView.Parked => query.Where(m => m.ParkedAt != null),
            _ => query,
        };

        var total = await query.CountAsync(ct);
        if (total == 0) return Page<OutboxMessageDto>.Empty(page);

        var rows = await query
            .OrderByDescending(m => m.Sequence)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(m => new OutboxMessageDto(m.Sequence, m.MessageId, m.Type, m.Payload,
                m.OccurredAt, m.ProcessedAt, m.Attempts, m.LastError, m.ParkedAt, m.NextAttemptAt))
            .ToListAsync(ct);

        return new Page<OutboxMessageDto>(rows, total, page.Number, page.Size);
    }
}
