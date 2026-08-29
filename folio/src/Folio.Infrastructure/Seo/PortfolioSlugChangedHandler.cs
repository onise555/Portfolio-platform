using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Seo;

/// <summary>
/// Proof that the outbox is load-bearing rather than decorative: these are the first real
/// subscribers. Both rewrite existing rows that pointed at the old slug, so a chain of
/// renames still resolves in a single hop.
/// </summary>

public sealed class PortfolioSlugChangedHandler : IOutboxMessageHandler
{
    private readonly FolioDbContext _db;

    public PortfolioSlugChangedHandler(FolioDbContext db) => _db = db;

    public string EventType => nameof(PortfolioSlugChanged);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<PortfolioSlugChanged>(message.Payload);

        var stale = await _db.Set<SlugRedirect>()
            .Where(r => r.Kind == "Portfolio" && r.NewSlug == payload.OldSlug)
            .ToListAsync(ct);

        foreach (var row in stale) row.NewSlug = payload.NewSlug;

        _db.Set<SlugRedirect>().Add(new SlugRedirect
        {
            Kind = "Portfolio",
            Scope = string.Empty,
            OldSlug = payload.OldSlug,
            NewSlug = payload.NewSlug,
            CreatedAt = message.OccurredAt
        });

        // Work-item redirects are scoped by portfolio slug, so they move too.
        var scoped = await _db.Set<SlugRedirect>()
            .Where(r => r.Kind == "WorkItem" && r.Scope == payload.OldSlug)
            .ToListAsync(ct);

        foreach (var row in scoped) row.Scope = payload.NewSlug;
    }
}
