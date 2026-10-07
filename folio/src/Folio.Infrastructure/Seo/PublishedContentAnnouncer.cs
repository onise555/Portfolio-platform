using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Seo;

/// <summary>
/// Tells the search engines when a case study goes up.
///
/// <para>BUILD-PLAN U6. An outbox handler rather than a step inside publishing, for the reason
/// every outbound call is: the publish is done and committed, and whether somebody else's service
/// answers has nothing to do with whether it worked. At-least-once delivery is harmless here -
/// announcing the same URL twice asks a crawler to look twice.</para>
///
/// <para>It needs the canonical host to build a URL at all, and that is the owner's own setting.
/// Without one there is no absolute address to announce, and the handler does nothing rather than
/// guessing a hostname.</para>
/// </summary>
public sealed class PublishedContentAnnouncer : IOutboxMessageHandler
{
    private readonly FolioDbContext _db;
    private readonly ISearchEnginePing _ping;

    public PublishedContentAnnouncer(FolioDbContext db, ISearchEnginePing ping)
    {
        _db = db;
        _ping = ping;
    }

    public string EventType => nameof(WorkItemPublished);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var published = JsonStore.Read<WorkItemPublished>(message.Payload);

        // A portfolio deleted since the event was raised has nothing left to announce.
        if (!await _db.Portfolios.AsNoTracking().AnyAsync(p => p.Id == published.PortfolioId, ct)) return;

        var host = await _db.SiteSettings.AsNoTracking()
            .Where(s => s.PortfolioId == published.PortfolioId && s.CanonicalHost != null)
            .Select(s => s.CanonicalHost)
            .FirstOrDefaultAsync(ct);

        if (string.IsNullOrWhiteSpace(host)) return;

        await _ping.Announce(
            PublicPaths.Absolute($"https://{host}", PublicPaths.Work(published.Slug)), ct);
    }
}
