using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Search;

public sealed record SearchPortfolioQuery(string PortfolioSlug, string Term, int? Page, int? Size)
    : IQuery<Page<SearchHitDto>>;

public sealed class SearchPortfolioHandler : IQueryHandler<SearchPortfolioQuery, Page<SearchHitDto>>
{
    private const int MinimumTermLength = 2;

    private readonly IPortfolioRepository _portfolios;
    private readonly ISearchIndex _index;

    public SearchPortfolioHandler(IPortfolioRepository portfolios, ISearchIndex index)
    {
        _portfolios = portfolios;
        _index = index;
    }

    public async Task<Result<Page<SearchHitDto>>> Handle(SearchPortfolioQuery q, CancellationToken ct)
    {
        var page = PageRequest.Of(q.Page, q.Size);

        var term = q.Term?.Trim() ?? string.Empty;
        if (term.Length < MinimumTermLength)
            return Result<Page<SearchHitDto>>.Fail(new Error("search.term_too_short",
                $"Search term must be at least {MinimumTermLength} characters."));

        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<Page<SearchHitDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        return Result<Page<SearchHitDto>>.Ok(await _index.Search(portfolio.Id, term, page, ct));
    }
}
