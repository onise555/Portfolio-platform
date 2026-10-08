using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ReplacePortfolioAwardsCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<AwardDto> Entries) : ICommand<bool>;

/// <summary>
/// The owner's own awards, replaced whole like the certificates. Each needs a title and an
/// issuer - an award with no named issuer is an unverifiable claim - and the link, when there is
/// one, is a real address.
/// </summary>
public sealed class ReplacePortfolioAwardsHandler : PortfolioCommandHandler<ReplacePortfolioAwardsCommand>
{
    private readonly IDateTimeProvider _clock;

    public ReplacePortfolioAwardsHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(ReplacePortfolioAwardsCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioAwardsCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ReplacePortfolioAwardsCommand c)
    {
        var entries = Mapping.All(c.Entries, dto =>
        {
            var url = Mapping.Optional(dto.Url, WebUrl.Create);
            if (url.IsFailure) return Result<AwardEntry>.Fail(url.Error);

            return AwardEntry.Create(dto.Title, dto.Issuer, dto.ReceivedOn, dto.Note, url.Value);
        });
        if (entries.IsFailure) return entries;

        return portfolio.ReplaceAwards(entries.Value, _clock);
    }
}
