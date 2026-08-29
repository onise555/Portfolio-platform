using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Work;

namespace Folio.Application.Feedbacks;

public sealed record ListFeedbackQuery(Guid ActorId, Guid PortfolioId, string? Status, int? Page, int? Size)
    : IQuery<Page<FeedbackAdminDto>>;

public sealed class ListFeedbackHandler : IQueryHandler<ListFeedbackQuery, Page<FeedbackAdminDto>>
{
    private readonly IFeedbackRepository _feedback;
    private readonly IPortfolioRepository _portfolios;

    public ListFeedbackHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios)
    {
        _feedback = feedback;
        _portfolios = portfolios;
    }

    public async Task<Result<Page<FeedbackAdminDto>>> Handle(ListFeedbackQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<Page<FeedbackAdminDto>>.Fail(portfolio.Error);

        var status = Mapping.ToOptionalEnum<ModerationStatus>(q.Status, "feedback.status");
        if (status.IsFailure) return Result<Page<FeedbackAdminDto>>.Fail(status.Error);

        var page = await _feedback.ListByPortfolio(
            portfolio.Value.Id, status.Value, PageRequest.Of(q.Page, q.Size), ct);

        return Result<Page<FeedbackAdminDto>>.Ok(page.Map(EngagementProjection.ToAdmin));
    }
}

public sealed record ListPublishedFeedbackQuery(string PortfolioSlug, int? Page, int? Size)
    : IQuery<Page<FeedbackPublicDto>>;

/// <summary>Public: published testimonials only, and never the author's email address.</summary>
public sealed class ListPublishedFeedbackHandler
    : IQueryHandler<ListPublishedFeedbackQuery, Page<FeedbackPublicDto>>
{
    private readonly IFeedbackRepository _feedback;
    private readonly IPortfolioRepository _portfolios;

    public ListPublishedFeedbackHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios)
    {
        _feedback = feedback;
        _portfolios = portfolios;
    }

    public async Task<Result<Page<FeedbackPublicDto>>> Handle(
        ListPublishedFeedbackQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<Page<FeedbackPublicDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        var page = await _feedback.ListPublished(portfolio.Id, PageRequest.Of(q.Page, q.Size), ct);
        return Result<Page<FeedbackPublicDto>>.Ok(page.Map(EngagementProjection.ToPublic));
    }
}
