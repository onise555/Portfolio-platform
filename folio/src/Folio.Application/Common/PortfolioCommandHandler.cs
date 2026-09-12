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
    private readonly IEntityVersions _versions;
    private readonly IRequestPreconditions _preconditions;

    protected PortfolioCommandHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow,
        IEntityVersions versions, IRequestPreconditions preconditions)
    {
        _portfolios = portfolios;
        _uow = uow;
        _versions = versions;
        _preconditions = preconditions;
    }

    protected abstract Guid ActorOf(TCommand command);

    protected abstract Guid PortfolioOf(TCommand command);

    /// <summary>
    /// The change itself. Most handlers are synchronous and override this; one that has to ask
    /// another repository first - the professions, which check their disciplines exist -
    /// overrides <see cref="ApplyAsync"/> instead and leaves this alone.
    /// </summary>
    protected virtual Result Apply(Portfolio portfolio, TCommand command) =>
        throw new InvalidOperationException($"{GetType().Name} overrides neither Apply nor ApplyAsync.");

    protected virtual Task<Result> ApplyAsync(Portfolio portfolio, TCommand command, CancellationToken ct) =>
        Task.FromResult(Apply(portfolio, command));

    public async Task<Result<bool>> Handle(TCommand command, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, PortfolioOf(command), ActorOf(command), ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        // Between loading and changing anything. Fourteen commands write to a portfolio and every
        // one of them shares this aggregate and its single stamp, so two tabs on two different
        // forms still overwrite each other - the aggregate is the unit EF checks, and it is the
        // unit a caller has to have read.
        //
        // Here rather than in an endpoint filter, and that is the whole point of the placement: a
        // filter runs before the load and has to fetch the version itself, which took the
        // portfolio write from five queries to six against the budget ARCHITECTURE 06 sets at
        // five. The aggregate is in memory by this line, so the comparison costs nothing.
        var precondition = ConditionalWrite.Check(loaded.Value, _versions, _preconditions);
        if (precondition.IsFailure) return Result<bool>.Fail(precondition.Error);

        var applied = await ApplyAsync(loaded.Value, command, ct);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }

}
