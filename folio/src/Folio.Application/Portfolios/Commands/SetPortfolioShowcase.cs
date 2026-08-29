using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record SetPortfolioShowcaseCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<Guid> WorkItemIds) : ICommand<bool>;

public sealed class SetPortfolioShowcaseHandler : PortfolioCommandHandler<SetPortfolioShowcaseCommand>
{
    public SetPortfolioShowcaseHandler(IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(portfolios, uow) { }

    protected override Guid ActorOf(SetPortfolioShowcaseCommand c) => c.ActorId;
    protected override Guid PortfolioOf(SetPortfolioShowcaseCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, SetPortfolioShowcaseCommand c) =>
        portfolio.SetShowcase(c.WorkItemIds.Select(id => new WorkItemId(id)).ToList());
}
