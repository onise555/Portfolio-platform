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

    protected abstract Result Apply(Portfolio portfolio, TCommand command);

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
        var precondition = Conditional(loaded.Value);
        if (precondition.IsFailure) return Result<bool>.Fail(precondition.Error);

        var applied = Apply(loaded.Value, command);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }

    /// <summary>
    /// Whether the caller was editing the version that is actually there.
    ///
    /// <para>A request that names no version is allowed through. Requiring one on every portfolio
    /// write would be a second decision - it breaks every existing caller, and the routes that do
    /// demand it say so at the edge, where a client can be told what to send before anything is
    /// loaded. This is the check for callers that did say, and for them it is exact.</para>
    /// </summary>
    private Result Conditional(Portfolio portfolio)
    {
        var expected = _preconditions.ExpectedVersion;

        if (string.IsNullOrWhiteSpace(expected)) return Result.Ok();

        var current = _versions.Of(portfolio);

        // Nothing to compare against. Refusing here would fail every write on a provider or a
        // test harness that does not track the stamp; passing silently would be a conditional
        // write that is not conditional. The middle answer is the honest one: the caller asked
        // for a guarantee this cannot give, so it is refused rather than pretended.
        if (current is null)
            return Result.Fail(new Error("concurrency.version_unavailable",
                "This resource cannot report a version, so a conditional write cannot be checked."));

        var matches = expected
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(tag => tag == "*" || string.Equals(tag, current, StringComparison.Ordinal));

        return matches
            ? Result.Ok()
            : Result.Fail(new Error("concurrency.version_mismatch",
                "This resource has changed since it was read. Read it again and re-apply the edit."));
    }
}
