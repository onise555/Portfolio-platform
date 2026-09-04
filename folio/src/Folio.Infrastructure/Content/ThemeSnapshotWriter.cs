using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Content;
using Folio.Domain.Presentation;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Content;

/// <summary>
/// Keeps the history of a theme, so a bad palette can be undone.
///
/// <para>BUILD-PLAN L8. The other two writers hang off a <em>publication</em>, because that is
/// when a page becomes something a reader can see. A theme has no publication of its own: it is
/// live the moment it is edited, on every page at once. So this hangs off the change itself,
/// which is also why a theme accumulates revisions faster than a case study does and why the
/// same twenty-revision ceiling matters more here.</para>
///
/// <para>An edit that changes nothing writes nothing, exactly as the others do: the payload hash
/// decides, so saving a theme without touching it does not push a real revision off the end of
/// the list.</para>
/// </summary>
public sealed class ThemeSnapshotWriter : IOutboxMessageHandler
{
    private readonly IPresentationProfileRepository _themes;
    private readonly IPortfolioRepository _portfolios;
    private readonly IContentSnapshotRepository _snapshots;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<ThemeSnapshotWriter> _logger;

    public ThemeSnapshotWriter(
        IPresentationProfileRepository themes, IPortfolioRepository portfolios,
        IContentSnapshotRepository snapshots, IUnitOfWork uow,
        IDateTimeProvider clock, ILogger<ThemeSnapshotWriter> logger)
    {
        _themes = themes;
        _portfolios = portfolios;
        _snapshots = snapshots;
        _uow = uow;
        _clock = clock;
        _logger = logger;
    }

    public string EventType => nameof(PresentationProfileChanged);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var changed = JsonStore.Read<PresentationProfileChanged>(message.Payload);

        var theme = await _themes.GetById(changed.ProfileId, ct);
        if (theme is null)
        {
            _logger.LogInformation("No theme {Id} to snapshot; it was removed.", changed.ProfileId);
            return;
        }

        // The author is the portfolio's owner rather than whoever made the request: a snapshot
        // outlives the session that caused it, and the owner is the one who has to read the list.
        var portfolio = await _portfolios.GetById(theme.PortfolioId, ct);
        if (portfolio is null)
        {
            _logger.LogInformation("No portfolio for theme {Id}; nothing to attribute.", changed.ProfileId);
            return;
        }

        var existing = await _snapshots.ForProfile(theme.Id, ct);
        var payload = ThemeContentRestorer.Capture(theme);

        var candidate = ContentSnapshot.ForProfile(
            theme.Id, existing.Count + 1, payload, portfolio.OwnerId, _clock);

        if (candidate.IsFailure)
        {
            _logger.LogWarning("Could not snapshot theme {Id}: {Error}.",
                theme.Id, candidate.Error.Code);
            return;
        }

        if (existing.Count > 0 && existing[0].HasSamePayloadAs(candidate.Value))
        {
            _logger.LogInformation("Theme {Id} saved unchanged; no snapshot written.", theme.Id);
            return;
        }

        _snapshots.Add(candidate.Value);

        foreach (var expired in existing.Where(s => s.Label is null).Skip(WorkItemSnapshotWriter.KeepRevisions - 1))
            _snapshots.Remove(expired);

        await _uow.SaveChangesAsync(ct);
    }
}
