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

public sealed class WorkItemSlugChangedHandler : IOutboxMessageHandler
{
    private readonly FolioDbContext _db;

    public WorkItemSlugChangedHandler(FolioDbContext db) => _db = db;

    public string EventType => nameof(WorkItemSlugChanged);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<WorkItemSlugChanged>(message.Payload);

        var item = await _db.WorkItems.FirstOrDefaultAsync(w => w.Id == payload.WorkItemId, ct);
        if (item is null) return;

        var portfolio = await _db.Portfolios.FirstOrDefaultAsync(p => p.Id == item.PortfolioId, ct);
        if (portfolio is null) return;

        var scope = portfolio.Slug.Value;

        var stale = await _db.Set<SlugRedirect>()
            .Where(r => r.Kind == "WorkItem" && r.Scope == scope && r.NewSlug == payload.OldSlug)
            .ToListAsync(ct);

        foreach (var row in stale) row.NewSlug = payload.NewSlug;

        _db.Set<SlugRedirect>().Add(new SlugRedirect
        {
            Kind = "WorkItem",
            Scope = scope,
            OldSlug = payload.OldSlug,
            NewSlug = payload.NewSlug,
            CreatedAt = message.OccurredAt
        });
    }
}
