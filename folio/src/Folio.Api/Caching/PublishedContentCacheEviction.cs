using Folio.Application.Abstractions;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;

namespace Folio.Api.Caching;

/// <summary>
/// Closes the loop the spec always intended: publishing content is a domain event, and the
/// event — not a timer, not a guess — is what invalidates the cache. Computed public responses
/// (sitemap, llms.txt, CV) can therefore be cached aggressively and still never go stale.
/// </summary>
public abstract class PublishedContentCacheEviction : IOutboxMessageHandler
{
    public const string PublicContentTag = "public-content";

    private readonly IOutputCacheStore _cache;
    private readonly IFolioCache _readThrough;
    private readonly FolioDbContext _db;
    private readonly ICdnPurger _edge;
    private readonly ILogger _logger;

    protected PublishedContentCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge, ILogger logger)
    {
        _cache = cache;
        _readThrough = readThrough;
        _db = db;
        _edge = edge;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        await _cache.EvictByTagAsync(PublicContentTag, ct);

        // The read-through layer as well as the output cache. These are two separate caches and
        // evicting only one leaves the other answering with content from before the publish -
        // which is the failure that hides behind "I cleared the cache".
        await EvictReadThrough(ct);

        // And the edge, by the same tag. SPEC 6.1 ends every row of its table here: event → tag
        // evict → Cloudflare purge-by-tag. A CDN that is not told goes on serving the old page
        // for the rest of its five minutes, which is the same failure one layer further out.
        await _edge.PurgeTags(new[] { PublicContentTag }, ct);

        _logger.LogInformation("Public content cache evicted after {EventType}.", message.Type);
    }

    /// <summary>
    /// Keys are per portfolio and per origin, and neither is in the event payload, so every
    /// published portfolio's key is dropped. The set is small - one row per portfolio - and the
    /// alternative is a key nobody can name and therefore nobody can evict.
    /// </summary>
    private async Task EvictReadThrough(CancellationToken ct)
    {
        var slugs = await _db.Portfolios.AsNoTracking()
            .Where(p => p.State == PublicationState.Published)
            .Select(p => p.Slug.Value)
            .ToListAsync(ct);

        foreach (var slug in slugs)
            foreach (var origin in await Origins(ct))
                await _readThrough.Evict($"jsonld:{slug}:{origin}", ct);
    }

    /// <summary>
    /// The origins a structured-data key can have been built under. Read from site settings
    /// rather than guessed: the canonical host is the one a crawler asked with.
    /// </summary>
    private async Task<IReadOnlyList<string>> Origins(CancellationToken ct)
    {
        var hosts = await _db.SiteSettings.AsNoTracking()
            .Where(s => s.CanonicalHost != null)
            .Select(s => s.CanonicalHost!)
            .ToListAsync(ct);

        // Both schemes, because the key is built from the request's own scheme and a site reached
        // over both would otherwise keep one of the two stale.
        return hosts
            .SelectMany(h => new[] { $"https://{h}", $"http://{h}" })
            .Distinct()
            .ToList();
    }
}

public sealed class WorkItemPublishedCacheEviction : PublishedContentCacheEviction
{
    public WorkItemPublishedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<WorkItemPublishedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(WorkItemPublished);
}

public sealed class PortfolioPublishedCacheEviction : PublishedContentCacheEviction
{
    public PortfolioPublishedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<PortfolioPublishedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(PortfolioPublished);
}

public sealed class PortfolioSlugChangedCacheEviction : PublishedContentCacheEviction
{
    public PortfolioSlugChangedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<PortfolioSlugChangedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(PortfolioSlugChanged);
}

// The rest of SPEC 6.1's table. Each of these events was already raised by the domain and had
// nothing listening - so a published testimonial, a new theme or an edited profile left every
// cached page showing what it said before.

public sealed class FeedbackPublishedCacheEviction : PublishedContentCacheEviction
{
    public FeedbackPublishedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<FeedbackPublishedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(Domain.Feedbacks.FeedbackPublished);
}

public sealed class ThemeChangedCacheEviction : PublishedContentCacheEviction
{
    public ThemeChangedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<ThemeChangedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(PortfolioThemeChanged);
}

public sealed class PresentationChangedCacheEviction : PublishedContentCacheEviction
{
    public PresentationChangedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<PresentationChangedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(Domain.Presentation.PresentationProfileChanged);
}

public sealed class ProfileUpdatedCacheEviction : PublishedContentCacheEviction
{
    public ProfileUpdatedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<ProfileUpdatedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(ProfileUpdated);
}

// Withdrawal, which is the half that was missing. Publishing may appear gradually - a cache that
// has not caught up shows slightly less than exists, and nobody is harmed. Taking something down
// may not: until these fire, the sitemap still lists the item, llms.txt still describes it and the
// CV still contains it, for as long as the entry lives. An owner who removes a case study means
// now, not within ten minutes.

public sealed class PortfolioUnpublishedCacheEviction : PublishedContentCacheEviction
{
    public PortfolioUnpublishedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<PortfolioUnpublishedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(PortfolioUnpublished);
}

public sealed class WorkItemUnpublishedCacheEviction : PublishedContentCacheEviction
{
    public WorkItemUnpublishedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<WorkItemUnpublishedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(WorkItemUnpublished);
}

public sealed class WorkItemArchivedCacheEviction : PublishedContentCacheEviction
{
    public WorkItemArchivedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<WorkItemArchivedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(WorkItemArchived);
}

/// <summary>
/// The ten mutators that change what a visitor sees without changing whether they can see it.
/// This is the eviction that was missing in ordinary use rather than at the edges: the CV is
/// built from Experience, Education, Certificates and Languages and is cached for ten minutes,
/// so until this existed, editing a job title left the published CV showing the previous one.
/// </summary>
public sealed class PortfolioContentChangedCacheEviction : PublishedContentCacheEviction
{
    public PortfolioContentChangedCacheEviction(
        IOutputCacheStore cache, IFolioCache readThrough, FolioDbContext db, ICdnPurger edge,
        ILogger<PortfolioContentChangedCacheEviction> logger) : base(cache, readThrough, db, edge, logger) { }

    public override string EventType => nameof(PortfolioContentChanged);
}
