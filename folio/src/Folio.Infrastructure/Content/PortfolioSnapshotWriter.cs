using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Content;
using Folio.Domain.Portfolios;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Content;

/// <summary>
/// The portfolio half of the undo, on the same terms as the work-item half: written by an outbox
/// handler on publication, skipped when the payload is identical, twenty revisions kept plus
/// every labelled one.
/// </summary>
public sealed class PortfolioSnapshotWriter : IOutboxMessageHandler
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<PortfolioSnapshotWriter> _logger;

    public PortfolioSnapshotWriter(
        IPortfolioRepository portfolios, IContentSnapshotRepository snapshots, IUnitOfWork uow,
        IDateTimeProvider clock, ILogger<PortfolioSnapshotWriter> logger)
    {
        _portfolios = portfolios;
        _snapshots = snapshots;
        _uow = uow;
        _clock = clock;
        _logger = logger;
    }

    public string EventType => nameof(PortfolioPublished);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var published = JsonStore.Read<PortfolioPublished>(message.Payload);

        var portfolio = await _portfolios.GetById(published.PortfolioId, ct);
        if (portfolio is null)
        {
            _logger.LogInformation("No portfolio {Id} to snapshot; it was removed.", published.PortfolioId);
            return;
        }

        var existing = await _snapshots.ForPortfolio(portfolio.Id, ct);
        var payload = JsonStore.Write(PortfolioContent.From(portfolio));

        var candidate = ContentSnapshot.ForPortfolio(
            portfolio.Id, existing.Count + 1, payload, portfolio.OwnerId, _clock);

        if (candidate.IsFailure)
        {
            _logger.LogWarning("Could not snapshot portfolio {Id}: {Error}.",
                portfolio.Id, candidate.Error.Code);
            return;
        }

        if (existing.Count > 0 && existing[0].HasSamePayloadAs(candidate.Value))
        {
            _logger.LogInformation("Portfolio {Id} republished unchanged; no snapshot written.", portfolio.Id);
            return;
        }

        _snapshots.Add(candidate.Value);

        foreach (var expired in existing.Where(s => s.Label is null).Skip(WorkItemSnapshotWriter.KeepRevisions - 1))
            _snapshots.Remove(expired);

        await _uow.SaveChangesAsync(ct);
    }
}
