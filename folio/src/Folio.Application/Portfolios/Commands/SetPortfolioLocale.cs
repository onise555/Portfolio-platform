using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

/// <summary>
/// Says what language the portfolio is written in.
///
/// <para>Only the default moves. Work items keep the language each was written in, so an owner
/// who switches an English site to Georgian does not silently relabel finished prose - the next
/// item they write starts in Georgian, and the old ones keep telling a crawler the truth.</para>
/// </summary>
public sealed record SetPortfolioLocaleCommand(Guid ActorId, Guid PortfolioId, string Locale) : ICommand<bool>;

public sealed class SetPortfolioLocaleHandler : PortfolioCommandHandler<SetPortfolioLocaleCommand>
{
    private readonly IDateTimeProvider _clock;

    public SetPortfolioLocaleHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow,
        IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(SetPortfolioLocaleCommand c) => c.ActorId;

    protected override Guid PortfolioOf(SetPortfolioLocaleCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, SetPortfolioLocaleCommand c) =>
        portfolio.SetDefaultLocale(c.Locale, _clock);
}
