using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Feedbacks;
using Folio.Domain.Feedbacks;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Moderation;

/// <summary>
/// With <c>Moderation:Automatic</c> on, every submission is screened as it lands, through the
/// same use case the owner's button runs, as the owner. Through the outbox so that a slow model
/// never slows a visitor's form, and after the notification handler has had the same event, so
/// the owner's phone shows the item before the verdict changes it.
///
/// <para>Nothing here throws. A model that is down is "stays pending" (SPEC §9), and a message
/// retried until the model came back would screen feedback the owner already handled.</para>
/// </summary>
public sealed class FeedbackScreeningHandler : IOutboxMessageHandler
{
    private readonly IOptions<ModerationOptions> _options;
    private readonly IFeedbackModerator _moderator;
    private readonly IFeedbackRepository _feedback;
    private readonly IPortfolioRepository _portfolios;
    private readonly ICommandHandler<ScreenFeedbackCommand, FeedbackAdminDto> _screen;
    private readonly ILogger<FeedbackScreeningHandler> _logger;

    public FeedbackScreeningHandler(
        IOptions<ModerationOptions> options, IFeedbackModerator moderator,
        IFeedbackRepository feedback, IPortfolioRepository portfolios,
        ICommandHandler<ScreenFeedbackCommand, FeedbackAdminDto> screen,
        ILogger<FeedbackScreeningHandler> logger)
    {
        _options = options;
        _moderator = moderator;
        _feedback = feedback;
        _portfolios = portfolios;
        _screen = screen;
        _logger = logger;
    }

    public string EventType => nameof(FeedbackSubmitted);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        if (!_options.Value.Automatic || !_moderator.IsAvailable) return;

        var submitted = JsonStore.Read<FeedbackSubmitted>(message.Payload);

        var feedback = await _feedback.GetById(submitted.FeedbackId, ct);
        if (feedback is null || feedback.Status != ModerationStatus.Pending || feedback.Screening is not null) return;

        // A private note is handled, never published or rejected, so a model has nothing to
        // decide about it - and reading somebody's note to the owner is not a model's business.
        if (feedback.Kind == FeedbackKind.PrivateNote) return;

        var portfolio = await _portfolios.GetById(feedback.PortfolioId, ct);
        if (portfolio is null) return;

        var screened = await _screen.Handle(new ScreenFeedbackCommand(portfolio.OwnerId.Value, feedback.Id.Value), ct);
        if (screened.IsFailure)
            _logger.LogInformation("Feedback {Id} was not screened automatically: {Code}.", feedback.Id, screened.Error.Code);
    }
}
