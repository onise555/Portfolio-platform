using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Content;

/// <summary>
/// Lets go of a deleted work item's id wherever it is still held.
///
/// <para>Three JSON collections carry a <c>WorkItemId</c>: the portfolio's showcase, the evidence
/// behind each skill emphasis, and a share link's highlights. The delete handler trimmed the
/// showcase and nothing trimmed the other two - so a skill went on claiming evidence that no
/// longer existed, and a share link went on highlighting a page that answered nothing. Neither a
/// foreign key nor <c>IReferenceGuard</c> could have caught it: both live inside JSON columns,
/// where the database sees one opaque string and the guard sees nothing at all.</para>
///
/// <para>Idempotent by construction. Dropping an id that is already gone changes nothing and
/// writes nothing, which is what at-least-once delivery requires of a handler.</para>
/// </summary>
public sealed class WorkItemDeletedReferenceCleanup : IOutboxMessageHandler
{
    private readonly FolioDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<WorkItemDeletedReferenceCleanup> _logger;

    public WorkItemDeletedReferenceCleanup(
        FolioDbContext db, IDateTimeProvider clock, ILogger<WorkItemDeletedReferenceCleanup> logger)
    {
        _db = db;
        _clock = clock;
        _logger = logger;
    }

    public string EventType => nameof(WorkItemDeleted);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<WorkItemDeleted>(message.Payload);
        var touched = 0;

        // Tracked, unlike most reads here, because these rows are about to be written back.
        var portfolio = await _db.Portfolios
            .FirstOrDefaultAsync(p => p.Id == payload.PortfolioId, ct);

        if (portfolio is not null && portfolio.DropEvidence(payload.WorkItemId, _clock)) touched++;

        // Every link of the portfolio, revoked and expired ones included: an expired link still
        // holds the id, and a link that is restored or read later would still be wrong.
        var links = await _db.ShareLinks
            .Where(l => l.PortfolioId == payload.PortfolioId)
            .ToListAsync(ct);

        foreach (var link in links)
            if (link.DropHighlight(payload.WorkItemId)) touched++;

        if (touched == 0) return;

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Deleted work item {WorkItemId} was released from {Count} reference(s).",
            payload.WorkItemId.Value, touched);
    }
}
