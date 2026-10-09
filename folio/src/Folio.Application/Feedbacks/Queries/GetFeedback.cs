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
    private readonly IWorkItemRepository _work;

    public GetFeedbackHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _feedback = feedback;
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<FeedbackAdminDto>> Handle(GetFeedbackQuery q, CancellationToken ct)
    {
        var feedback = await _feedback.GetById(new FeedbackId(q.FeedbackId), ct);
        if (feedback is null) return Result<FeedbackAdminDto>.Fail(ApplicationErrors.FeedbackNotFound);

        var portfolio = await PortfolioAccess.ForOwner(_portfolios, feedback.PortfolioId.Value, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<FeedbackAdminDto>.Fail(portfolio.Error);

        // What it is about, by name: the piece's title, which the list resolved and this read did
        // not - the detail said "a piece of work" for every one - and the face's.
        var piece = feedback.Target.WorkItemId is { } workItemId ? await _work.GetById(workItemId, ct) : null;

        return Result<FeedbackAdminDto>.Ok(EngagementProjection.ToAdmin(feedback, piece?.Title,
            EngagementProjection.FaceTitle(portfolio.Value, feedback)));
    }
}
