using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;

namespace Folio.Application.Feedbacks;

public sealed record ModerateFeedbackCommand(
    Guid ActorId, Guid FeedbackId, bool Approve, string? RejectionReason) : ICommand<bool>;

public sealed record ReplyToFeedbackCommand(Guid ActorId, Guid FeedbackId, string Text) : ICommand<bool>;

/// <summary>
/// Consent arriving after the fact. Most testimonials consent on the form, but the ordinary human
/// route is a reply to an email a week later, and without somewhere to record that the owner is
/// left holding a testimonial they may publish and cannot.
///
/// <para>The owner records it because the owner is who receives the reply. That is not the owner
/// consenting on the author's behalf: the domain refuses a second recording, so the date cannot
/// be moved once it is set, and what is stored is when the yes arrived rather than when it
/// became convenient.</para>
/// </summary>
public sealed record RecordFeedbackConsentCommand(Guid ActorId, Guid FeedbackId) : ICommand<bool>;

public sealed record DeleteFeedbackCommand(Guid ActorId, Guid FeedbackId) : ICommand<bool>;

/// <summary>Load feedback, verify the acting user owns its portfolio, then act.</summary>
public abstract class FeedbackCommandHandler<TCommand> : ICommandHandler<TCommand, bool>
    where TCommand : ICommand<bool>
{
    /// <summary>
    /// A property rather than a protected field: a field is assignable from any subclass, and a
    /// base class that hands out writable state has no way to be sure what its own methods will
    /// find when they run.
    /// </summary>
    protected IFeedbackRepository Feedback { get; }
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    protected FeedbackCommandHandler(
        IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        Feedback = feedback;
        _portfolios = portfolios;
        _uow = uow;
    }

    protected abstract Guid ActorOf(TCommand command);
    protected abstract Guid FeedbackOf(TCommand command);
    protected abstract Result Apply(Domain.Feedbacks.Feedback feedback, TCommand command);

    public async Task<Result<bool>> Handle(TCommand command, CancellationToken ct)
    {
        var feedback = await Feedback.GetById(new FeedbackId(FeedbackOf(command)), ct);
        if (feedback is null) return Result<bool>.Fail(ApplicationErrors.FeedbackNotFound);

        var portfolio = await _portfolios.GetById(feedback.PortfolioId, ct);
        if (portfolio is null) return Result<bool>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != ActorOf(command))
            return Result<bool>.Fail(ApplicationErrors.PortfolioForbidden);

        var applied = Apply(feedback, command);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class RecordFeedbackConsentHandler : FeedbackCommandHandler<RecordFeedbackConsentCommand>
{
    private readonly IDateTimeProvider _clock;

    public RecordFeedbackConsentHandler(
        IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(feedback, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(RecordFeedbackConsentCommand c) => c.ActorId;
    protected override Guid FeedbackOf(RecordFeedbackConsentCommand c) => c.FeedbackId;

    protected override Result Apply(Feedback feedback, RecordFeedbackConsentCommand c) =>
        feedback.RecordConsent(_clock);
}

public sealed class ModerateFeedbackHandler : FeedbackCommandHandler<ModerateFeedbackCommand>
{
    private readonly IDateTimeProvider _clock;

    public ModerateFeedbackHandler(
        IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(feedback, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(ModerateFeedbackCommand c) => c.ActorId;
    protected override Guid FeedbackOf(ModerateFeedbackCommand c) => c.FeedbackId;

    protected override Result Apply(Domain.Feedbacks.Feedback feedback, ModerateFeedbackCommand c) =>
        c.Approve ? feedback.Approve(_clock) : feedback.Reject(c.RejectionReason ?? string.Empty);
}

public sealed class ReplyToFeedbackHandler : FeedbackCommandHandler<ReplyToFeedbackCommand>
{
    private readonly IDateTimeProvider _clock;

    public ReplyToFeedbackHandler(
        IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(feedback, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(ReplyToFeedbackCommand c) => c.ActorId;
    protected override Guid FeedbackOf(ReplyToFeedbackCommand c) => c.FeedbackId;

    protected override Result Apply(Domain.Feedbacks.Feedback feedback, ReplyToFeedbackCommand c) =>
        feedback.ReplyTo(c.Text, _clock);
}

public sealed class DeleteFeedbackHandler : FeedbackCommandHandler<DeleteFeedbackCommand>
{
    public DeleteFeedbackHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(feedback, portfolios, uow) { }

    protected override Guid ActorOf(DeleteFeedbackCommand c) => c.ActorId;
    protected override Guid FeedbackOf(DeleteFeedbackCommand c) => c.FeedbackId;

    protected override Result Apply(Domain.Feedbacks.Feedback feedback, DeleteFeedbackCommand c)
    {
        Feedback.Remove(feedback);
        return Result.Ok();
    }
}

public sealed record WithdrawFeedbackCommand(Guid ActorId, Guid FeedbackId, string Reason) : ICommand<bool>;

public sealed class WithdrawFeedbackHandler : FeedbackCommandHandler<WithdrawFeedbackCommand>
{
    public WithdrawFeedbackHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(feedback, portfolios, uow) { }

    protected override Guid ActorOf(WithdrawFeedbackCommand c) => c.ActorId;
    protected override Guid FeedbackOf(WithdrawFeedbackCommand c) => c.FeedbackId;

    protected override Result Apply(Domain.Feedbacks.Feedback feedback, WithdrawFeedbackCommand c) =>
        feedback.Withdraw(c.Reason);
}
