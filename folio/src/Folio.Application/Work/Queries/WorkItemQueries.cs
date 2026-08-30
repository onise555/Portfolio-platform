using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

public sealed record GetWorkItemByIdQuery(Guid ActorId, Guid WorkItemId) : IQuery<WorkItemDto>;

public sealed class GetWorkItemByIdHandler : IQueryHandler<GetWorkItemByIdQuery, WorkItemDto>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;

    public GetWorkItemByIdHandler(IWorkItemRepository work, IPortfolioRepository portfolios)
    {
        _work = work;
        _portfolios = portfolios;
    }

    public async Task<Result<WorkItemDto>> Handle(GetWorkItemByIdQuery q, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForOwner(_work, _portfolios, q.WorkItemId, q.ActorId, ct);
        return loaded.IsFailure
            ? Result<WorkItemDto>.Fail(loaded.Error)
            : Result<WorkItemDto>.Ok(WorkItemProjection.ToDto(loaded.Value));
    }
}

public sealed record GetPublishedWorkItemQuery(string PortfolioSlug, string WorkSlug) : IQuery<WorkItemDto>;

public sealed class GetPublishedWorkItemHandler : IQueryHandler<GetPublishedWorkItemQuery, WorkItemDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public GetPublishedWorkItemHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<WorkItemDto>> Handle(GetPublishedWorkItemQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<WorkItemDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var item = await _work.GetBySlug(portfolio.Id, q.WorkSlug, ct);
        if (item is null || item.State != PublicationState.Published)
            return Result<WorkItemDto>.Fail(ApplicationErrors.WorkNotFound);

        return Result<WorkItemDto>.Ok(WorkItemProjection.ToDto(item));
    }
}

public sealed record ListWorkItemsQuery(
    Guid ActorId, Guid PortfolioId, string? Facets, string? DisciplineIds, string? TagIds,
    int? Page, int? Size)
    : IQuery<Page<WorkItemSummaryDto>>;

public sealed class ListWorkItemsHandler : IQueryHandler<ListWorkItemsQuery, Page<WorkItemSummaryDto>>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public ListWorkItemsHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<Page<WorkItemSummaryDto>>> Handle(ListWorkItemsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<Page<WorkItemSummaryDto>>.Fail(portfolio.Error);

        var filter = WorkFilterMapper.FromQuery(q.Facets, q.DisciplineIds, q.TagIds);
        if (filter.IsFailure) return Result<Page<WorkItemSummaryDto>>.Fail(filter.Error);

        var page = await _work.ListByPortfolio(
            portfolio.Value.Id, filter.Value, publishedOnly: false, PageRequest.Of(q.Page, q.Size), ct);

        return Result<Page<WorkItemSummaryDto>>.Ok(page.Map(WorkItemProjection.ToSummary));
    }
}

public sealed record ListPublishedWorkQuery(
    string PortfolioSlug, string? Facets, string? DisciplineIds, string? TagIds, int? Page, int? Size)
    : IQuery<Page<WorkItemSummaryDto>>;

public sealed class ListPublishedWorkHandler : IQueryHandler<ListPublishedWorkQuery, Page<WorkItemSummaryDto>>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public ListPublishedWorkHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<Page<WorkItemSummaryDto>>> Handle(ListPublishedWorkQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<Page<WorkItemSummaryDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        var filter = WorkFilterMapper.FromQuery(q.Facets, q.DisciplineIds, q.TagIds);
        if (filter.IsFailure) return Result<Page<WorkItemSummaryDto>>.Fail(filter.Error);

        var page = await _work.ListByPortfolio(
            portfolio.Id, filter.Value, publishedOnly: true, PageRequest.Of(q.Page, q.Size), ct);

        return Result<Page<WorkItemSummaryDto>>.Ok(page.Map(WorkItemProjection.ToSummary));
    }
}
