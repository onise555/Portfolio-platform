using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Feedbacks;

public sealed record GetFeedbackQuery(Guid ActorId, Guid FeedbackId) : IQuery<FeedbackAdminDto>;

/// <summary>
/// Every collection in this API has an item resource. Without one, a client that has just
/// moderated an entry has to re-fetch a whole page to see the result.
/// </summary>
public sealed class GetFeedbackHandler : IQueryHandler<GetFeedbackQuery, FeedbackAdminDto>
{
    private readonly IFeedbackRepository _feedback;
    private readonly IPortfolioRepository _portfolios;

    public GetFeedbackHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios)
    {
        _feedback = feedback;
        _portfolios = portfolios;
    }

    public async Task<Result<FeedbackAdminDto>> Handle(GetFeedbackQuery q, CancellationToken ct)
    {
        var feedback = await _feedback.GetById(new FeedbackId(q.FeedbackId), ct);
        if (feedback is null) return Result<FeedbackAdminDto>.Fail(ApplicationErrors.FeedbackNotFound);

        var portfolio = await PortfolioAccess.ForOwner(_portfolios, feedback.PortfolioId.Value, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<FeedbackAdminDto>.Fail(portfolio.Error);

        return Result<FeedbackAdminDto>.Ok(EngagementProjection.ToAdmin(feedback));
    }
}
