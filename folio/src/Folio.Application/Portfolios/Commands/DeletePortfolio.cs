using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Application.Portfolios;

public sealed record DeletePortfolioCommand(Guid ActorId, Guid PortfolioId) : ICommand<bool>;

/// <summary>
/// A hard delete, because a portfolio is personal data and "delete" has to mean gone (GDPR).
/// Everything scoped to it goes with it — leaving orphaned work items or feedback behind
/// would be a slow leak of the data the user asked to remove.
/// </summary>
public sealed class DeletePortfolioHandler : ICommandHandler<DeletePortfolioCommand, bool>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IPortfolioCascade _cascade;
    private readonly IUnitOfWork _uow;

    public DeletePortfolioHandler(
        IPortfolioRepository portfolios, IPortfolioCascade cascade, IUnitOfWork uow)
    {
        _portfolios = portfolios;
        _cascade = cascade;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeletePortfolioCommand command, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, command.PortfolioId, command.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var portfolio = loaded.Value;

        // One call rather than a repository per aggregate. This handler used to name four of the
        // eleven kinds of row a portfolio owns, and the seven it did not name outlived it -
        // reachable by nothing, deletable by no one, and still holding what the owner asked to
        // have removed. The list lives in one place now so a guardrail can check it is complete.
        await _cascade.Erase(portfolio.Id, ct);

        _portfolios.Remove(portfolio);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
