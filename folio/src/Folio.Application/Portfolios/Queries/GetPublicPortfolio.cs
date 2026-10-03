using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Portfolios;

public sealed record GetPublicPortfolioQuery(string Slug, string? Language = null) : IQuery<PublicPortfolioResult>;

/// <summary>
/// Either the page, or where it moved to. Both are answers to "what is at this address", so both
/// belong to the same question — the endpoint's remaining job is to pick 200 or 301.
/// </summary>
public sealed record PublicPortfolioResult(PortfolioPublicDto? Portfolio, string? MovedToSlug);

/// <summary>
/// The visitor-facing read. It knows that a slug which resolves to nothing may simply have been
/// renamed — knowledge that lived in the endpoint before, together with a hard-coded error code.
/// A draft still answers not_found: it was never public, so there is nothing to redirect to.
/// </summary>
public sealed class GetPublicPortfolioHandler : IQueryHandler<GetPublicPortfolioQuery, PublicPortfolioResult>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly ITechnologyRepository _technologies;
    private readonly ISlugRedirectStore _redirects;
    private readonly IMediaAssetRepository _media;
    private readonly IWorkItemRepository _work;

    public GetPublicPortfolioHandler(
        IPortfolioRepository portfolios, ITechnologyRepository technologies, ISlugRedirectStore redirects,
        IMediaAssetRepository media, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _technologies = technologies;
        _redirects = redirects;
        _media = media;
        _work = work;
    }

    public async Task<Result<PublicPortfolioResult>> Handle(GetPublicPortfolioQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.Slug, ct);

        if (portfolio is { State: PublicationState.Published })
        {
            var names = await TechnologyNames.For(_technologies, portfolio, ct);
            var media = await MediaRefs.Resolve(_media, portfolio.MediaReferences(), ct);

            // The work a skill cites as evidence, as links. Published only: a draft cited as
            // proof is a link to a 404, and a visitor is told nothing about it.
            var cited = portfolio.Skills.SelectMany(s => s.Evidence).ToHashSet();
            var work = cited.Count == 0
                ? new Dictionary<Guid, WorkRefDto>()
                : (await _work.ListAll(portfolio.Id, publishedOnly: true, ct))
                    .Where(w => cited.Contains(w.Id))
                    .ToDictionary(w => w.Id.Value, w => new WorkRefDto(w.Id.Value, w.Title, w.Slug.Value));

            return Result<PublicPortfolioResult>.Ok(
                new PublicPortfolioResult(PortfolioProjection.ToPublic(portfolio, names, media: media, work: work, language: q.Language), null));
        }

        // Only a genuinely absent slug can be a rename; a draft was never reachable.
        if (portfolio is null)
        {
            var current = await _redirects.ResolvePortfolio(q.Slug, ct);
            if (current is not null)
                return Result<PublicPortfolioResult>.Ok(new PublicPortfolioResult(null, current));
        }

        return Result<PublicPortfolioResult>.Fail(ApplicationErrors.PortfolioNotFound);
    }
}
