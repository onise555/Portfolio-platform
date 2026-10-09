using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;

namespace Folio.Application.Feedbacks;

/// <summary>
/// SPEC §3.5: have the model read one piece of feedback and act on its verdict. The owner can
/// ask for it from the queue; with <c>Moderation:Automatic</c> on, every submission is screened
/// as it lands. Either way the actor is the owner, because the decision is theirs to answer for.
/// </summary>
public sealed record ScreenFeedbackCommand(Guid ActorId, Guid FeedbackId) : ICommand<FeedbackAdminDto>;

public sealed class ScreenFeedbackHandler : ICommandHandler<ScreenFeedbackCommand, FeedbackAdminDto>
{
    private readonly IFeedbackRepository _feedback;
    private readonly IPortfolioRepository _portfolios;
    private readonly IFeedbackModerator _moderator;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public ScreenFeedbackHandler(
        IFeedbackRepository feedback, IPortfolioRepository portfolios, IFeedbackModerator moderator,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _feedback = feedback;
        _portfolios = portfolios;
        _moderator = moderator;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<FeedbackAdminDto>> Handle(ScreenFeedbackCommand command, CancellationToken ct)
    {
        var feedback = await _feedback.GetById(new FeedbackId(command.FeedbackId), ct);
        if (feedback is null) return Result<FeedbackAdminDto>.Fail(ApplicationErrors.FeedbackNotFound);

        var portfolio = await _portfolios.GetById(feedback.PortfolioId, ct);
        if (portfolio is null) return Result<FeedbackAdminDto>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != command.ActorId)
            return Result<FeedbackAdminDto>.Fail(ApplicationErrors.PortfolioForbidden);

        if (feedback.Status != ModerationStatus.Pending)
            return Result<FeedbackAdminDto>.Fail(new Error("feedback.not_pending", "Only pending feedback can be screened."));
        if (feedback.Screening is not null)
            return Result<FeedbackAdminDto>.Fail(new Error("feedback.screened", "This feedback has already been screened."));

        if (!_moderator.IsAvailable)
            return Result<FeedbackAdminDto>.Fail(new Error("moderation.unavailable",
                "No model is configured to screen feedback; moderate it by hand."));

        var verdict = await _moderator.Screen(feedback, ct);
        if (verdict is null)
            return Result<FeedbackAdminDto>.Fail(new Error("moderation.unavailable",
                "The model could not read this feedback just now; it stays pending."));

        var screened = feedback.Screen(verdict.Verdict, verdict.Reason, _clock);
        if (screened.IsFailure) return Result<FeedbackAdminDto>.Fail(screened.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<FeedbackAdminDto>.Ok(EngagementProjection.ToAdmin(feedback, null, EngagementProjection.FaceTitle(portfolio, feedback)));
    }
}
