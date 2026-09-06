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
        {
            if (link.DropHighlight(payload.WorkItemId)) touched++;

            // A link scoped to one work item exists to show that item. With the item gone it
            // shows nothing, so it is revoked rather than left to open on an empty page: the
            // recipient is told the link is no longer active, which is true, instead of being
            // shown a portfolio that looks broken.
            if (link.ScopedTo == payload.WorkItemId && link.RevokedAt is null
                && link.Revoke(_clock).IsSuccess) touched++;
        }

        // The item's own revision history. Nothing can be restored into a work item that no
        // longer exists, so these are the item's rows and go with it.
        var snapshots = await _db.ContentSnapshots
            .Where(s => s.WorkItem == payload.WorkItemId)
            .ToListAsync(ct);

        if (snapshots.Count > 0)
        {
            _db.ContentSnapshots.RemoveRange(snapshots);
            touched += snapshots.Count;
        }

        // Only a Board can name a work item, and a Board must have one - "a board belongs to a
        // work item; name which one". So there is no unscoping to do here: a board without its
        // item is not a board with a missing field, it is an aggregate that cannot legally exist.
        // The board goes; the media in it does not, because MediaCollectionItem points at assets
        // that are the owner's and survive on their own.
        var boards = await _db.MediaCollections
            .Where(c => c.WorkItem == payload.WorkItemId)
            .ToListAsync(ct);

        if (boards.Count > 0)
        {
            _db.MediaCollections.RemoveRange(boards);
            touched += boards.Count;
        }

        // Feedback keeps its words and stops pointing at a page that will not load. The target is
        // inside a JSON column, so this is filtered in memory over one portfolio's rows rather
        // than in SQL - bounded, and the only way to read it at all.
        var feedbacks = await _db.Feedbacks
            .Where(f => f.PortfolioId == payload.PortfolioId)
            .ToListAsync(ct);

        foreach (var feedback in feedbacks)
            if (feedback.Target.WorkItemId == payload.WorkItemId && feedback.Detach()) touched++;

        // A throughline survives one of its citations going away, exactly as an essay survives a
        // dead link. Also a JSON column, also read per portfolio.
        var threads = await _db.Threads
            .Where(t => t.PortfolioId == payload.PortfolioId)
            .ToListAsync(ct);

        foreach (var thread in threads)
        {
            if (!thread.DropEvidence(payload.WorkItemId)) continue;

            touched++;

            // A throughline carries at least two pieces, because one piece is not an argument -
            // it is a link, and the portfolio already has links. Losing a citation is survivable;
            // falling below the minimum is not, and leaving the thread there would leave an
            // aggregate the domain would refuse to construct. So it goes, and it is logged,
            // because deleting somebody's argument is not a quiet consequence.
            if (thread.Evidence.Count >= Domain.Threads.Thread.MinEvidence) continue;

            _db.Threads.Remove(thread);

            _logger.LogInformation(
                "Throughline {Slug} was removed: deleting work item {WorkItemId} left it with "
                + "{Count} piece(s) of evidence, below the {Minimum} a throughline needs.",
                thread.Slug.Value, payload.WorkItemId.Value,
                thread.Evidence.Count, Domain.Threads.Thread.MinEvidence);
        }

        if (touched == 0) return;

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Deleted work item {WorkItemId} was released from {Count} reference(s).",
            payload.WorkItemId.Value, touched);
    }
}
