using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Work;

/// <summary>
/// What a piece of work won.
///
/// <para>On the work item and not on the portfolio, per SCHEMA: a certificate is a fact about the
/// person and belongs to the portfolio, while a jam placement, a festival selection or a
/// hackathon result is a fact about the thing that won it. Detaching them would give a list of
/// achievements with nothing under each saying what earned it.</para>
/// </summary>
public sealed record ReplaceWorkItemAwardsCommand(
    Guid ActorId, Guid WorkItemId, IReadOnlyList<AwardDto> Awards) : ICommand<bool>;

public sealed class ReplaceWorkItemAwardsHandler : ICommandHandler<ReplaceWorkItemAwardsCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public ReplaceWorkItemAwardsHandler(
        IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(ReplaceWorkItemAwardsCommand c, CancellationToken ct)
    {
        var item = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (item.IsFailure) return Result<bool>.Fail(item.Error);

        var entries = Mapping.All(c.Awards, dto =>
        {
            var url = Mapping.Optional(dto.Url, WebUrl.Create);
            if (url.IsFailure) return Result<AwardEntry>.Fail(url.Error);

            return AwardEntry.Create(dto.Title, dto.Issuer, dto.ReceivedOn, dto.Note, url.Value);
        });
        if (entries.IsFailure) return Result<bool>.Fail(entries.Error);

        var replaced = item.Value.ReplaceAwards(entries.Value);
        if (replaced.IsFailure) return Result<bool>.Fail(replaced.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
