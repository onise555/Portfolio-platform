using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Site;

// The owner's reads of their pages. Until these existed the admin listed pages through the
// portfolio export - every piece, every asset, the audit log - to find the drafts, and could
// update a page only with `If-Match: *`, because no read handed out the version the update
// demands. The public reads stay what they were: published pages only, in one language.

/// <summary>Every page of the portfolio, drafts included, in the owner's order.</summary>
public sealed record ListOwnerPagesQuery(Guid ActorId, Guid PortfolioId) : IQuery<IReadOnlyList<PageDto>>;

/// <summary>One page, whatever its state. The endpoint puts its version in the ETag.</summary>
public sealed record ReadPageQuery(Guid ActorId, Guid PageId) : IQuery<PageDto>;

/// <summary>The translations the page has, each whole.</summary>
public sealed record ListPageTranslationsQuery(Guid ActorId, Guid PageId) : IQuery<IReadOnlyList<PageTranslationDto>>;

public sealed class ListOwnerPagesHandler : IQueryHandler<ListOwnerPagesQuery, IReadOnlyList<PageDto>>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IMediaAssetRepository _media;

    public ListOwnerPagesHandler(IPageRepository pages, IPortfolioRepository portfolios, IMediaAssetRepository media)
    {
        _pages = pages;
        _portfolios = portfolios;
        _media = media;
    }

    public async Task<Result<IReadOnlyList<PageDto>>> Handle(ListOwnerPagesQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<PageDto>>.Fail(portfolio.Error);

        var pages = await _pages.ListByPortfolio(portfolio.Value.Id, publishedOnly: false, ct);

        // One resolve for the whole list rather than one per page.
        var media = (await MediaRefs.Resolve(_media, pages.SelectMany(p => p.MediaReferences()).ToHashSet(), ct))
            .ToDictionary(m => m.Id);

        return Result<IReadOnlyList<PageDto>>.Ok(pages
            .OrderBy(p => p.Order)
            .Select(p => PageMapper.ToDto(p,
                p.MediaReferences().Select(id => media.GetValueOrDefault(id.Value)).OfType<MediaRefDto>().ToList(),
                null, portfolio.Value.DefaultLocale))
            .ToList());
    }
}

public sealed class ReadPageHandler : IQueryHandler<ReadPageQuery, PageDto>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IMediaAssetRepository _media;

    public ReadPageHandler(IPageRepository pages, IPortfolioRepository portfolios, IMediaAssetRepository media)
    {
        _pages = pages;
        _portfolios = portfolios;
        _media = media;
    }

    public async Task<Result<PageDto>> Handle(ReadPageQuery q, CancellationToken ct)
    {
        var page = await PageAccess.ForOwner(_pages, _portfolios, q.PageId, q.ActorId, ct);
        if (page.IsFailure) return Result<PageDto>.Fail(page.Error);

        var portfolio = await _portfolios.GetById(page.Value.PortfolioId, ct);
        var media = await MediaRefs.Resolve(_media, page.Value.MediaReferences(), ct);
        return Result<PageDto>.Ok(PageMapper.ToDto(page.Value, media, null, portfolio?.DefaultLocale));
    }
}

public sealed class ListPageTranslationsHandler : IQueryHandler<ListPageTranslationsQuery, IReadOnlyList<PageTranslationDto>>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;

    public ListPageTranslationsHandler(IPageRepository pages, IPortfolioRepository portfolios)
    {
        _pages = pages;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<PageTranslationDto>>> Handle(ListPageTranslationsQuery q, CancellationToken ct)
    {
        var page = await PageAccess.ForOwner(_pages, _portfolios, q.PageId, q.ActorId, ct);
        if (page.IsFailure) return Result<IReadOnlyList<PageTranslationDto>>.Fail(page.Error);

        return Result<IReadOnlyList<PageTranslationDto>>.Ok(page.Value.Translations
            .OrderBy(t => t.Language, StringComparer.Ordinal)
            .Select(t => new PageTranslationDto(t.Language, t.Title, t.Blocks.Select(BlockMapper.FromDomain).ToList()))
            .ToList());
    }
}
