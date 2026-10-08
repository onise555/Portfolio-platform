using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Notifications;
using Folio.Domain.Common;
using Folio.Domain.Notifications;

namespace Folio.Application.Feedbacks;

// The private side of the queue. A testimonial is published or rejected; a private note, and a
// question the owner chooses not to put on the page, is dealt with - marked handled, answered by
// email - and none of that makes anything public. Until these existed a handed-off note could
// leave the queue only by being approved, which would have published words written to the owner
// alone, or rejected, which told the record it was judged.

public sealed record MarkFeedbackHandledCommand(Guid ActorId, Guid FeedbackId) : ICommand<bool>;

public sealed record ReopenFeedbackCommand(Guid ActorId, Guid FeedbackId) : ICommand<bool>;

/// <summary>Answers the author privately, by email, through the outbox.</summary>
public sealed record AnswerFeedbackCommand(Guid ActorId, Guid FeedbackId, string Body) : ICommand<bool>;

public sealed class MarkFeedbackHandledHandler : FeedbackCommandHandler<MarkFeedbackHandledCommand>
{
    private readonly IDateTimeProvider _clock;

    public MarkFeedbackHandledHandler(
        IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
        : base(feedback, portfolios, uow) => _clock = clock;

    protected override Guid ActorOf(MarkFeedbackHandledCommand c) => c.ActorId;
    protected override Guid FeedbackOf(MarkFeedbackHandledCommand c) => c.FeedbackId;

    protected override Result Apply(Domain.Feedbacks.Feedback feedback, MarkFeedbackHandledCommand c) =>
        feedback.MarkHandled(_clock);
}

public sealed class ReopenFeedbackHandler : FeedbackCommandHandler<ReopenFeedbackCommand>
{
    public ReopenFeedbackHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(feedback, portfolios, uow) { }

    protected override Guid ActorOf(ReopenFeedbackCommand c) => c.ActorId;
    protected override Guid FeedbackOf(ReopenFeedbackCommand c) => c.FeedbackId;

    protected override Result Apply(Domain.Feedbacks.Feedback feedback, ReopenFeedbackCommand c) =>
        feedback.Reopen();
}

/// <summary>
/// The owner writes back to whoever left a note or a question, at the address they gave.
///
/// <para>Queued, not sent here: the domain raises <c>FeedbackAnswered</c> in the same transaction
/// that records the answer, and the outbox delivers it - so a mail server that is restarting
/// costs a retry rather than an answer recorded as sent that never left. Refused up front when
/// this server has no email configured, because the sender would otherwise report success for a
/// message nobody will ever receive.</para>
/// </summary>
public sealed class AnswerFeedbackHandler : FeedbackCommandHandler<AnswerFeedbackCommand>
{
    private readonly IIntegrationStatus _integrations;
    private readonly IDateTimeProvider _clock;

    public AnswerFeedbackHandler(
        IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow,
        IIntegrationStatus integrations, IDateTimeProvider clock)
        : base(feedback, portfolios, uow)
    {
        _integrations = integrations;
        _clock = clock;
    }

    protected override Guid ActorOf(AnswerFeedbackCommand c) => c.ActorId;
    protected override Guid FeedbackOf(AnswerFeedbackCommand c) => c.FeedbackId;

    protected override Result Apply(Domain.Feedbacks.Feedback feedback, AnswerFeedbackCommand c)
    {
        // The feedback's own refusals first - no address, a testimonial - since those are about
        // what the owner is looking at, and the server's configuration is not.
        if (feedback.Kind == Domain.Feedbacks.FeedbackKind.Testimonial || feedback.Author.Email is null)
            return feedback.AnswerPrivately(c.Body, _clock);

        var email = ChannelAvailability.Require(_integrations, Channel.Email);
        return email.IsFailure ? email : feedback.AnswerPrivately(c.Body, _clock);
    }
}
