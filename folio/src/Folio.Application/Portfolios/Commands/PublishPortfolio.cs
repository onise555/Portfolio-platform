using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record PublishPortfolioCommand(Guid ActorId, Guid PortfolioId) : ICommand<bool>;

public sealed class PublishPortfolioHandler : PortfolioCommandHandler<PublishPortfolioCommand>
{
    private readonly IDateTimeProvider _clock;

    public PublishPortfolioHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(PublishPortfolioCommand c) => c.ActorId;
    protected override Guid PortfolioOf(PublishPortfolioCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, PublishPortfolioCommand c) => portfolio.Publish(_clock);
}
