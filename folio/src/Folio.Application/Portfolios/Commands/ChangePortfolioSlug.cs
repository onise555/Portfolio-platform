using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ChangePortfolioSlugCommand(Guid ActorId, Guid PortfolioId, string Slug) : ICommand<bool>;

/// <summary>
/// Changing a published slug raises PortfolioSlugChanged, which the outbox turns into a 301
/// redirect entry — so an existing link in a recruiter's inbox keeps working.
/// </summary>
public sealed class ChangePortfolioSlugHandler : ICommandHandler<ChangePortfolioSlugCommand, bool>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public ChangePortfolioSlugHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(ChangePortfolioSlugCommand command, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, command.PortfolioId, command.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var slug = Slug.Create(command.Slug);
        if (slug.IsFailure) return Result<bool>.Fail(slug.Error);

        if (slug.Value.Value != loaded.Value.Slug.Value && await _portfolios.SlugExists(slug.Value.Value, ct))
            return Result<bool>.Fail(ApplicationErrors.PortfolioSlugTaken);

        var changed = loaded.Value.ChangeSlug(slug.Value, _clock);
        if (changed.IsFailure) return Result<bool>.Fail(changed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
