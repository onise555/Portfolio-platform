using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record UnpublishPortfolioCommand(Guid ActorId, Guid PortfolioId) : ICommand<bool>;

public sealed class UnpublishPortfolioHandler : PortfolioCommandHandler<UnpublishPortfolioCommand>
{
    public UnpublishPortfolioHandler(IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(portfolios, uow) { }

    protected override Guid ActorOf(UnpublishPortfolioCommand c) => c.ActorId;
    protected override Guid PortfolioOf(UnpublishPortfolioCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, UnpublishPortfolioCommand c) => portfolio.Unpublish();
}
