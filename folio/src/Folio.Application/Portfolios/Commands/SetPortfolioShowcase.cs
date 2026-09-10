using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;

namespace Folio.Application.Portfolios;

public sealed record SetPortfolioShowcaseCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<Guid> WorkItemIds) : ICommand<bool>;

/// <summary>
/// The pieces on the home page, and the rule that stops them all being the same thing.
///
/// <para>ARCHITECTURE 02.4 names both the rule and its code: if a portfolio has published work in
/// more than one discipline, the showcase must cover at least two of them, refused as
/// <c>portfolio.showcase_single_discipline</c>. Its own summary of why is the reason it earns the
/// extra read — <em>the home page can never become a backend-only page, neither by accident nor
/// by laziness</em>. The domain had the limit and the duplicate rule and not this one.</para>
///
/// <para>Conditional on purpose. A portfolio that genuinely holds one discipline is not asked to
/// invent a second, and neither is one with nothing published yet: the rule bites only when the
/// portfolio itself proves a second discipline was available and was left out.</para>
///
/// <para>Checked here rather than in <c>Portfolio</c>, because it is the one showcase rule the
/// aggregate cannot see. A showcase holds work item ids and disciplines live on the work items,
/// which are a different aggregate — ARCHITECTURE 05 puts no foreign key across that boundary, so
/// the domain would have to be handed the answer in order to check it. This handler can read it.
/// That is also why this one does not use <c>PortfolioCommandHandler</c>: its <c>Apply</c> is
/// synchronous, which is the right shape for every rule the aggregate can answer alone.</para>
///
/// <para>Standing outside that base used to mean standing outside the conditional write with it,
/// and this handler was named in an allowance saying so - two tabs on the home page could
/// overwrite each other's showcase, silently, while every other portfolio write refused. The
/// check does not belong to the base; it needs the aggregate, the version and what the caller
/// asked for. <see cref="ConditionalWrite"/> is all three, and both callers run the same
/// comparison now.</para>
/// </summary>
public sealed class SetPortfolioShowcaseHandler : ICommandHandler<SetPortfolioShowcaseCommand, bool>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IUnitOfWork _uow;
    private readonly IEntityVersions _versions;
    private readonly IRequestPreconditions _preconditions;
    private readonly IDateTimeProvider _clock;

    public SetPortfolioShowcaseHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, IUnitOfWork uow,
        IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _work = work;
        _uow = uow;
        _versions = versions;
        _preconditions = preconditions;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(SetPortfolioShowcaseCommand c, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        // Before the work items are read, so a caller editing a stale version is refused without
        // spending the query that check costs.
        var precondition = ConditionalWrite.Check(loaded.Value, _versions, _preconditions);
        if (precondition.IsFailure) return Result<bool>.Fail(precondition.Error);

        var chosen = c.WorkItemIds.Select(id => new WorkItemId(id)).ToList();

        var spread = await CoversTwoDisciplines(loaded.Value.Id, chosen, ct);
        if (spread.IsFailure) return Result<bool>.Fail(spread.Error);

        var applied = loaded.Value.SetShowcase(chosen, _clock);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }

    private async Task<Result> CoversTwoDisciplines(
        PortfolioId portfolioId, IReadOnlyList<WorkItemId> chosen, CancellationToken ct)
    {
        // An empty showcase is not a silo, it is an absence. Clearing it is how an owner starts
        // again, and refusing that would make the rule a trap rather than a guard.
        if (chosen.Count == 0) return Result.Ok();

        var published = await _work.ListAll(portfolioId, publishedOnly: true, ct);

        var available = published.SelectMany(w => w.Disciplines).Distinct().Count();

        // Nothing to spread across. A portfolio with one discipline published, or none, is
        // telling the truth about itself by showing one.
        if (available < 2) return Result.Ok();

        var covered = published
            .Where(w => chosen.Contains(w.Id))
            .SelectMany(w => w.Disciplines)
            .Distinct()
            .Count();

        return covered >= 2
            ? Result.Ok()
            : Result.Fail(new Error("portfolio.showcase_single_discipline",
                "This portfolio publishes work in more than one discipline, so the showcase must "
                + "feature at least two."));
    }
}
