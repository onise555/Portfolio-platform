using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Work;

/// <summary>
/// Every award on every published work item, newest first, each naming the work it was for.
/// The Awards section reads this; the case study keeps its own copy inline.
/// </summary>
public sealed record ListAwardsQuery(string PortfolioSlug) : IQuery<IReadOnlyList<PortfolioAwardDto>>;

public sealed class ListAwardsHandler : IQueryHandler<ListAwardsQuery, IReadOnlyList<PortfolioAwardDto>>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public ListAwardsHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<IReadOnlyList<PortfolioAwardDto>>> Handle(ListAwardsQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != Domain.Work.PublicationState.Published)
            return Result<IReadOnlyList<PortfolioAwardDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        var items = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);

        // The owner's own awards sit in the same list, naming no piece: a reader sorting by
        // date sees one record, not two.
        var own = portfolio.Awards.Select(a => new PortfolioAwardDto(
            a.Title, a.Issuer, a.ReceivedOn, a.Note, a.Url?.Value, null, null, null));

        return Result<IReadOnlyList<PortfolioAwardDto>>.Ok(items
            .SelectMany(w => w.Awards.Select(a => new PortfolioAwardDto(
                a.Title, a.Issuer, a.ReceivedOn, a.Note, a.Url?.Value,
                w.Id.Value, w.Title, w.Slug.Value)))
            .Concat(own)
            .OrderByDescending(a => a.ReceivedOn)
            .ThenBy(a => a.Title, StringComparer.Ordinal)
            .ToList());
    }
}
