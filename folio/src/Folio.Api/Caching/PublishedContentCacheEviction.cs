using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Microsoft.AspNetCore.OutputCaching;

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
    private readonly ILogger _logger;

    protected PublishedContentCacheEviction(IOutputCacheStore cache, ILogger logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        await _cache.EvictByTagAsync(PublicContentTag, ct);
        _logger.LogInformation("Public content cache evicted after {EventType}.", message.Type);
    }
}

public sealed class WorkItemPublishedCacheEviction : PublishedContentCacheEviction
{
    public WorkItemPublishedCacheEviction(
        IOutputCacheStore cache, ILogger<WorkItemPublishedCacheEviction> logger) : base(cache, logger) { }

    public override string EventType => nameof(WorkItemPublished);
}

public sealed class PortfolioPublishedCacheEviction : PublishedContentCacheEviction
{
    public PortfolioPublishedCacheEviction(
        IOutputCacheStore cache, ILogger<PortfolioPublishedCacheEviction> logger) : base(cache, logger) { }

    public override string EventType => nameof(PortfolioPublished);
}

public sealed class PortfolioSlugChangedCacheEviction : PublishedContentCacheEviction
{
    public PortfolioSlugChangedCacheEviction(
        IOutputCacheStore cache, ILogger<PortfolioSlugChangedCacheEviction> logger) : base(cache, logger) { }

    public override string EventType => nameof(PortfolioSlugChanged);
}
