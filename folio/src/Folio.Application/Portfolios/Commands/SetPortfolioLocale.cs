using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Application.Portfolios;

/// <summary>
/// Says what language the portfolio is written in.
///
/// <para>Only the default moves. Work items keep the language each was written in, so an owner
/// who switches an English site to Georgian does not silently relabel finished prose - the next
/// item they write starts in Georgian, and the old ones keep telling a crawler the truth.</para>
/// </summary>
public sealed record SetPortfolioLocaleCommand(Guid ActorId, Guid PortfolioId, string Locale) : ICommand<bool>;

public sealed class SetPortfolioLocaleHandler : ICommandHandler<SetPortfolioLocaleCommand, bool>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public SetPortfolioLocaleHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(SetPortfolioLocaleCommand command, CancellationToken ct)
    {
        var loaded = await PortfolioAccess.ForOwner(_portfolios, command.PortfolioId, command.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var applied = loaded.Value.SetDefaultLocale(command.Locale, _clock);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
