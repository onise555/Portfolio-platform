using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Pages;
using Folio.Domain.Work;

namespace Folio.Application.Site;

// Standing pages: privacy, imprint, "uses", "now". Reading is public because a privacy notice
// nobody can read is not a privacy notice; everything else is the owner's.

public sealed record ListPagesQuery(string PortfolioSlug, string? Language = null) : IQuery<IReadOnlyList<PageSummaryDto>>;

public sealed record GetPageQuery(string PortfolioSlug, string PageSlug, string? Language = null) : IQuery<PageDto>;

public sealed record CreatePageCommand(
    Guid ActorId, Guid PortfolioId, string Kind, string Slug, string Title,
    bool ShowInFooter, int Order, bool ShowInHeader = false) : ICommand<Guid>;

public sealed record UpdatePageCommand(
    Guid ActorId, Guid PageId, string Title, string Slug, int Order, bool ShowInFooter,
    string? MetaTitle, string? MetaDescription, Guid? OgImageId = null,
    bool ShowInHeader = false) : ICommand<bool>;

public sealed record ReplacePageBlocksCommand(
    Guid ActorId, Guid PageId, IReadOnlyList<BlockDto> Blocks) : ICommand<int>;

public sealed record PublishPageCommand(Guid ActorId, Guid PageId) : ICommand<bool>;

/// <summary>SPEC 19: a page in another language, title and blocks together. Upsert.</summary>
public sealed record SetPageTranslationCommand(
    Guid ActorId, Guid PageId, string Language, string Title, IReadOnlyList<BlockDto> Blocks) : ICommand<bool>;

public sealed record RemovePageTranslationCommand(Guid ActorId, Guid PageId, string Language) : ICommand<bool>;

public sealed class SetPageTranslationHandler : ICommandHandler<SetPageTranslationCommand, bool>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public SetPageTranslationHandler(IPageRepository pages, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _pages = pages;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetPageTranslationCommand c, CancellationToken ct)
    {
        var page = await PageAccess.ForOwner(_pages, _portfolios, c.PageId, c.ActorId, ct);
        if (page.IsFailure) return Result<bool>.Fail(page.Error);

        // The page's own language is the portfolio's: a page does not carry one, and a
        // translation into it would be a second page in the same language.
        var portfolio = await _portfolios.GetById(page.Value.PortfolioId, ct);
        if (portfolio is not null && Translation.Normalise(c.Language) == portfolio.DefaultLocale)
            return Result<bool>.Fail(new Error("translation.primary",
                $"{portfolio.DefaultLocale} is this portfolio's own language and the page is written in it."));

        var blocks = new List<ContentBlock>();
        for (var i = 0; i < c.Blocks.Count; i++)
        {
            var built = BlockMapper.ToDomain(i, c.Blocks[i]);
            if (built.IsFailure) return Result<bool>.Fail(built.Error);
            blocks.Add(built.Value);
        }

        var translation = PageTranslation.Create(c.Language, c.Title, blocks);
        if (translation.IsFailure) return Result<bool>.Fail(translation.Error);

        var set = page.Value.SetTranslation(translation.Value);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class RemovePageTranslationHandler : ICommandHandler<RemovePageTranslationCommand, bool>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public RemovePageTranslationHandler(IPageRepository pages, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _pages = pages;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RemovePageTranslationCommand c, CancellationToken ct)
    {
        var page = await PageAccess.ForOwner(_pages, _portfolios, c.PageId, c.ActorId, ct);
        if (page.IsFailure) return Result<bool>.Fail(page.Error);

        var removed = page.Value.RemoveTranslation(c.Language);
        if (removed.IsFailure) return Result<bool>.Fail(removed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed record UnpublishPageCommand(Guid ActorId, Guid PageId) : ICommand<bool>;

public sealed record DeletePageCommand(Guid ActorId, Guid PageId) : ICommand<bool>;

public sealed class ListPagesHandler : IQueryHandler<ListPagesQuery, IReadOnlyList<PageSummaryDto>>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;

    public ListPagesHandler(IPageRepository pages, IPortfolioRepository portfolios)
    {
        _pages = pages;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<PageSummaryDto>>> Handle(ListPagesQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<IReadOnlyList<PageSummaryDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        var pages = await _pages.ListByPortfolio(portfolio.Id, publishedOnly: true, ct);

        return Result<IReadOnlyList<PageSummaryDto>>.Ok(
            pages.Select(p => PageMapper.ToSummary(p, q.Language, portfolio.DefaultLocale)).ToList());
    }
}

public sealed class GetPageHandler : IQueryHandler<GetPageQuery, PageDto>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IMediaAssetRepository _media;

    public GetPageHandler(IPageRepository pages, IPortfolioRepository portfolios, IMediaAssetRepository media)
    {
        _pages = pages;
        _portfolios = portfolios;
        _media = media;
    }

    public async Task<Result<PageDto>> Handle(GetPageQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<PageDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var page = await _pages.GetBySlug(portfolio.Id, q.PageSlug, ct);

        // A draft page answers not-found rather than forbidden: to a visitor it does not exist,
        // and saying "it exists but you cannot see it" leaks what is being worked on.
        if (page is null || page.State != PublicationState.Published)
            return Result<PageDto>.Fail(ApplicationErrors.PageNotFound);

        var media = await MediaRefs.Resolve(_media, page.MediaReferences(), ct);
        return Result<PageDto>.Ok(PageMapper.ToDto(page, media, q.Language, portfolio.DefaultLocale));
    }
}

public sealed class CreatePageHandler : ICommandHandler<CreatePageCommand, Guid>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public CreatePageHandler(IPageRepository pages, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _pages = pages;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreatePageCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        var kind = Mapping.ToEnum<PageKind>(c.Kind, "page.kind");
        if (kind.IsFailure) return Result<Guid>.Fail(kind.Error);

        var slug = Slug.Create(c.Slug);
        if (slug.IsFailure) return Result<Guid>.Fail(slug.Error);

        if (await _pages.SlugExists(portfolio.Value.Id, slug.Value.Value, ct))
            return Result<Guid>.Fail(new Error("page.slug_taken", "That page address is already used."));

        var page = Page.Create(portfolio.Value.Id, kind.Value, slug.Value, c.Title, c.ShowInFooter, c.Order, c.ShowInHeader);
        if (page.IsFailure) return Result<Guid>.Fail(page.Error);

        _pages.Add(page.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(page.Value.Id.Value);
    }
}

public sealed class UpdatePageHandler : ICommandHandler<UpdatePageCommand, bool>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IRedirectRepository _redirects;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public UpdatePageHandler(
        IPageRepository pages, IPortfolioRepository portfolios, IRedirectRepository redirects,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _pages = pages;
        _portfolios = portfolios;
        _redirects = redirects;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(UpdatePageCommand c, CancellationToken ct)
    {
        var page = await PageAccess.ForOwner(_pages, _portfolios, c.PageId, c.ActorId, ct);
        if (page.IsFailure) return Result<bool>.Fail(page.Error);

        var slug = Slug.Create(c.Slug);
        if (slug.IsFailure) return Result<bool>.Fail(slug.Error);

        if (slug.Value.Value != page.Value.Slug.Value
            && await _pages.SlugExists(page.Value.PortfolioId, slug.Value.Value, ct))
            return Result<bool>.Fail(new Error("page.slug_taken", "That page address is already used."));

        var renamed = page.Value.Rename(c.Title, c.Order, c.ShowInFooter, c.ShowInHeader);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        // A published page that moves leaves its old address answering with the new one; a
        // draft has no address anybody holds.
        var previous = page.Value.Slug.Value;
        var moved = page.Value.ChangeSlug(slug.Value);
        if (moved.IsFailure) return Result<bool>.Fail(moved.Error);

        if (page.Value.State == PublicationState.Published)
        {
            var kept = await AddressMoves.Record(_redirects, page.Value.PortfolioId,
                PublicPaths.Page(previous), PublicPaths.Page(slug.Value.Value), _clock, ct);
            if (kept.IsFailure) return Result<bool>.Fail(kept.Error);
        }

        var seo = SeoMetadata.Create(c.MetaTitle, c.MetaDescription,
            c.OgImageId is { } og ? new MediaId(og) : null);
        if (seo.IsFailure) return Result<bool>.Fail(seo.Error);

        var applied = page.Value.UpdateSeo(seo.Value);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class ReplacePageBlocksHandler : ICommandHandler<ReplacePageBlocksCommand, int>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public ReplacePageBlocksHandler(IPageRepository pages, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _pages = pages;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(ReplacePageBlocksCommand c, CancellationToken ct)
    {
        var page = await PageAccess.ForOwner(_pages, _portfolios, c.PageId, c.ActorId, ct);
        if (page.IsFailure) return Result<int>.Fail(page.Error);

        // Order comes from position, as it does for a work item: the editor sends an array and
        // reordering is a re-send rather than a separate protocol.
        var blocks = new List<ContentBlock>();
        for (var i = 0; i < c.Blocks.Count; i++)
        {
            var built = BlockMapper.ToDomain(i, c.Blocks[i]);
            if (built.IsFailure) return Result<int>.Fail(built.Error);
            blocks.Add(built.Value);
        }

        var replaced = page.Value.ReplaceBlocks(blocks);
        if (replaced.IsFailure) return Result<int>.Fail(replaced.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<int>.Ok(blocks.Count);
    }
}

public sealed class PublishPageHandler : ICommandHandler<PublishPageCommand, bool>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public PublishPageHandler(IPageRepository pages, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _pages = pages;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(PublishPageCommand c, CancellationToken ct)
    {
        var page = await PageAccess.ForOwner(_pages, _portfolios, c.PageId, c.ActorId, ct);
        if (page.IsFailure) return Result<bool>.Fail(page.Error);

        var published = page.Value.Publish();
        if (published.IsFailure) return Result<bool>.Fail(published.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class UnpublishPageHandler : ICommandHandler<UnpublishPageCommand, bool>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public UnpublishPageHandler(IPageRepository pages, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _pages = pages;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UnpublishPageCommand c, CancellationToken ct)
    {
        var page = await PageAccess.ForOwner(_pages, _portfolios, c.PageId, c.ActorId, ct);
        if (page.IsFailure) return Result<bool>.Fail(page.Error);

        var unpublished = page.Value.Unpublish();
        if (unpublished.IsFailure) return Result<bool>.Fail(unpublished.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DeletePageHandler : ICommandHandler<DeletePageCommand, bool>
{
    private readonly IPageRepository _pages;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public DeletePageHandler(IPageRepository pages, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _pages = pages;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeletePageCommand c, CancellationToken ct)
    {
        var page = await PageAccess.ForOwner(_pages, _portfolios, c.PageId, c.ActorId, ct);
        if (page.IsFailure) return Result<bool>.Fail(page.Error);

        _pages.Remove(page.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

internal static class PageAccess
{
    public static async Task<Result<Page>> ForOwner(
        IPageRepository pages, IPortfolioRepository portfolios,
        Guid pageId, Guid actorId, CancellationToken ct)
    {
        var page = await pages.GetById(new PageId(pageId), ct);
        if (page is null) return Result<Page>.Fail(ApplicationErrors.PageNotFound);

        var portfolio = await portfolios.GetById(page.PortfolioId, ct);
        if (portfolio is null) return Result<Page>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != actorId) return Result<Page>.Fail(ApplicationErrors.PortfolioForbidden);

        return Result<Page>.Ok(page);
    }
}

public static class PageMapper
{
    /// <summary>
    /// <paramref name="language"/> picks a translation when the page has one; the page's own
    /// text otherwise, reported as <paramref name="defaultLocale"/>, which is the portfolio's.
    /// </summary>
    public static PageSummaryDto ToSummary(Page p, string? language = null, string? defaultLocale = null)
    {
        var text = p.InLanguage(language);
        return new(p.Id.Value, p.Slug.Value, text.Title, p.Kind.ToString(), p.State.ToString(),
            p.ShowInFooter, p.Order, p.ShowInHeader, text.Language ?? defaultLocale);
    }

    public static PageDto ToDto(
        Page p, IReadOnlyList<MediaRefDto>? media = null, string? language = null, string? defaultLocale = null)
    {
        var text = p.InLanguage(language);
        return new(p.Id.Value, p.Slug.Value, text.Title, p.Kind.ToString(), p.State.ToString(),
            p.ShowInFooter, p.Order, p.ShowInHeader,
            new SeoDto(p.Seo.MetaTitle, p.Seo.MetaDescription, p.Seo.OgImage?.Value),
            text.Blocks.Select(BlockMapper.FromDomain).ToList(),
            media ?? [],
            text.Language ?? defaultLocale,
            p.Translations.Select(t => t.Language).OrderBy(l => l, StringComparer.Ordinal).ToList());
    }
}
