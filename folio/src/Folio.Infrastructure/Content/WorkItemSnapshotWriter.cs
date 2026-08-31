using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Content;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Persistence.Json;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Content;

/// <summary>
/// Writes a snapshot of a work item every time it is published.
///
/// <para>An outbox handler rather than a step inside the publish command, because publishing
/// already raises the event and the snapshot is not part of what publishing means: if writing the
/// copy failed, the publish should still have happened. At-least-once delivery is why the hash
/// exists - a redelivered message finds an identical payload and writes nothing.</para>
///
/// <para>Retention lives here rather than on the aggregate. Twenty revisions plus every labelled
/// one, kept forever: a label is somebody saying "this is the version I want back", and a policy
/// that could delete it would make labelling pointless. At roughly forty kilobytes a case study
/// that is under a megabyte per item, which is not worth being cleverer about.</para>
/// </summary>
public sealed class WorkItemSnapshotWriter : IOutboxMessageHandler
{
    public const int KeepRevisions = 20;

    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<WorkItemSnapshotWriter> _logger;

    public WorkItemSnapshotWriter(
        IWorkItemRepository work, IPortfolioRepository portfolios,
        IContentSnapshotRepository snapshots, IUnitOfWork uow,
        IDateTimeProvider clock, ILogger<WorkItemSnapshotWriter> logger)
    {
        _work = work;
        _portfolios = portfolios;
        _snapshots = snapshots;
        _uow = uow;
        _clock = clock;
        _logger = logger;
    }

    public string EventType => nameof(WorkItemPublished);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var published = JsonStore.Read<WorkItemPublished>(message.Payload);

        var item = await _work.GetById(published.WorkItemId, ct);
        if (item is null)
        {
            // Published and then deleted before the message was delivered. Nothing to copy, and
            // nothing wrong: at-least-once means handlers meet a world that has moved on.
            _logger.LogInformation("No work item {Id} to snapshot; it was removed.", published.WorkItemId);
            return;
        }

        // The author is the portfolio's owner. The event does not carry it, and inventing one
        // would put a name on a record whose whole purpose is to say who changed what.
        var portfolio = await _portfolios.GetById(item.PortfolioId, ct);
        if (portfolio is null)
        {
            _logger.LogInformation("No portfolio for work item {Id}; nothing to attribute a snapshot to.", item.Id);
            return;
        }

        var existing = await _snapshots.ForWorkItem(item.Id, ct);
        var payload = JsonStore.Write(WorkItemContent.From(item));

        var candidate = ContentSnapshot.ForWorkItem(
            item.Id, existing.Count + 1, payload, portfolio.OwnerId, _clock);

        if (candidate.IsFailure)
        {
            _logger.LogWarning("Could not snapshot work item {Id}: {Error}.",
                item.Id, candidate.Error.Code);
            return;
        }

        // A republish that changed nothing is a common thing to do by accident, and a history
        // full of identical revisions is a history nobody reads.
        if (existing.Count > 0 && existing[0].HasSamePayloadAs(candidate.Value))
        {
            _logger.LogInformation("Work item {Id} republished unchanged; no snapshot written.", item.Id);
            return;
        }

        _snapshots.Add(candidate.Value);

        foreach (var expired in existing.Where(s => s.Label is null).Skip(KeepRevisions - 1))
            _snapshots.Remove(expired);

        await _uow.SaveChangesAsync(ct);
    }
}
