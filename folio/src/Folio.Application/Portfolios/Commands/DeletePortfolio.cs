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
    private readonly IWorkItemRepository _work;
    private readonly IFeedbackRepository _feedback;
    private readonly IShareLinkRepository _links;
    private readonly IPresentationProfileRepository _themes;
    private readonly IUnitOfWork _uow;

    public DeletePortfolioHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, IFeedbackRepository feedback,
        IShareLinkRepository links, IPresentationProfileRepository themes, IUnitOfWork uow)
    {
        _portfolios = portfolios;
        _work = work;
        _feedback = feedback;
        _links = links;
        _themes = themes;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeletePortfolioCommand command, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, command.PortfolioId, command.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var portfolio = loaded.Value;

        foreach (var item in await _work.ListAll(portfolio.Id, publishedOnly: false, ct))
            _work.Remove(item);

        foreach (var entry in await _feedback.ListAll(portfolio.Id, ct))
            _feedback.Remove(entry);

        foreach (var link in await _links.ListByPortfolio(portfolio.Id, ct))
            _links.Remove(link);

        foreach (var theme in await _themes.ListByPortfolio(portfolio.Id, ct))
            _themes.Remove(theme);

        _portfolios.Remove(portfolio);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
