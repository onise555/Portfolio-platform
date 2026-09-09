using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record UnpublishPortfolioCommand(Guid ActorId, Guid PortfolioId) : ICommand<bool>;

public sealed class UnpublishPortfolioHandler : PortfolioCommandHandler<UnpublishPortfolioCommand>
{
    private readonly IDateTimeProvider _clock;

    public UnpublishPortfolioHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(UnpublishPortfolioCommand c) => c.ActorId;
    protected override Guid PortfolioOf(UnpublishPortfolioCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, UnpublishPortfolioCommand c) => portfolio.Unpublish(_clock);
}
