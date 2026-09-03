using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Pages;
using Folio.Domain.Site;

namespace Folio.Application.Abstractions;

// The management layer's reads. Each is small and portfolio-scoped by nature: a site has one
// settings row, a handful of pages, a short list of redirects and presets.

public interface ISiteSettingsRepository
{
    Task<SiteSettings?> ForPortfolio(PortfolioId portfolioId, CancellationToken ct);
    void Add(SiteSettings settings);
}

public interface IPageRepository
{
    Task<Page?> GetById(PageId id, CancellationToken ct);

    /// <summary>By slug, for the public route. Published or not - the caller decides.</summary>
    Task<Page?> GetBySlug(PortfolioId portfolioId, string slug, CancellationToken ct);

    Task<bool> SlugExists(PortfolioId portfolioId, string slug, CancellationToken ct);
    Task<IReadOnlyList<Page>> ListByPortfolio(PortfolioId portfolioId, bool publishedOnly, CancellationToken ct);
    void Add(Page page);
    void Remove(Page page);
}

public interface IRedirectRepository
{
    Task<Redirect?> GetById(RedirectId id, CancellationToken ct);
    Task<Redirect?> ForPath(PortfolioId portfolioId, string fromPath, CancellationToken ct);
    Task<IReadOnlyList<Redirect>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct);
    void Add(Redirect redirect);
    void Remove(Redirect redirect);
}

public interface ISpecPresetRepository
{
    Task<SpecPreset?> GetById(SpecPresetId id, CancellationToken ct);
    Task<IReadOnlyList<SpecPreset>> ListByPortfolio(PortfolioId portfolioId, CancellationToken ct);
    void Add(SpecPreset preset);
    void Remove(SpecPreset preset);
}

public interface IMediaCollectionRepository
{
    Task<MediaCollection?> GetById(MediaCollectionId id, CancellationToken ct);
    Task<IReadOnlyList<MediaCollection>> ListByOwner(UserId ownerId, CancellationToken ct);
    void Add(MediaCollection collection);
    void Remove(MediaCollection collection);
}
