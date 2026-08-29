using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Common;

/// <summary>
/// Every owner-scoped portfolio command runs the same three steps: load, authorize, save.
/// Only the middle step differs, so only the middle step is written per use case. A handler
/// that forgot the authorization check would be a security hole that reads like ordinary
/// code — making it structurally impossible is worth the small abstraction.
/// </summary>
public abstract class PortfolioCommandHandler<TCommand> : ICommandHandler<TCommand, bool>
    where TCommand : ICommand<bool>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    protected PortfolioCommandHandler(IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _portfolios = portfolios;
        _uow = uow;
    }

    protected abstract Guid ActorOf(TCommand command);

    protected abstract Guid PortfolioOf(TCommand command);

    protected abstract Result Apply(Portfolio portfolio, TCommand command);

    public async Task<Result<bool>> Handle(TCommand command, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, PortfolioOf(command), ActorOf(command), ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var applied = Apply(loaded.Value, command);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
