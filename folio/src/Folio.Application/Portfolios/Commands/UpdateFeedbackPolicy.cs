using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record UpdateFeedbackPolicyCommand(
    Guid ActorId, Guid PortfolioId,
    bool AcceptsFeedback, bool RequiresApproval, bool AllowsAnonymous, bool RequiresRating) : ICommand<bool>;

public sealed class UpdateFeedbackPolicyHandler : PortfolioCommandHandler<UpdateFeedbackPolicyCommand>
{
    private readonly IDateTimeProvider _clock;

    public UpdateFeedbackPolicyHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(UpdateFeedbackPolicyCommand c) => c.ActorId;
    protected override Guid PortfolioOf(UpdateFeedbackPolicyCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, UpdateFeedbackPolicyCommand c) =>
        portfolio.UpdateFeedbackPolicy(new FeedbackPolicy(
            c.AcceptsFeedback, c.RequiresApproval, c.AllowsAnonymous, c.RequiresRating), _clock);
}
