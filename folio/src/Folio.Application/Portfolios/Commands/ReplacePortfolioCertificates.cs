using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ReplacePortfolioCertificatesCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<CertificateDto> Entries) : ICommand<bool>;

public sealed class ReplacePortfolioCertificatesHandler : PortfolioCommandHandler<ReplacePortfolioCertificatesCommand>
{
    private readonly IDateTimeProvider _clock;

    public ReplacePortfolioCertificatesHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(ReplacePortfolioCertificatesCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioCertificatesCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ReplacePortfolioCertificatesCommand c)
    {
        var entries = Mapping.All(c.Entries, dto =>
        {
            var url = Mapping.Optional(dto.CredentialUrl, WebUrl.Create);
            if (url.IsFailure) return Result<CertificateEntry>.Fail(url.Error);

            return CertificateEntry.Create(dto.Title, dto.Issuer, dto.IssuedOn, url.Value,
                dto.ImageId is null ? null : new MediaId(dto.ImageId.Value),
                Fields(dto.DisciplineIds), dto.CredentialId);
        });
        if (entries.IsFailure) return entries;

        return portfolio.ReplaceCertificates(entries.Value, _clock);
    }

    /// <summary>The practices an entry is filed under, as ids. Absent is unattributed.</summary>
    private static IReadOnlyList<DisciplineId> Fields(IReadOnlyList<Guid>? ids) =>
        (ids ?? Array.Empty<Guid>()).Select(d => new DisciplineId(d)).ToList();

}
