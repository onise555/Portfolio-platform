using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ReplacePortfolioEducationCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<EducationDto> Entries) : ICommand<bool>;

public sealed class ReplacePortfolioEducationHandler : PortfolioCommandHandler<ReplacePortfolioEducationCommand>
{
    private readonly IDateTimeProvider _clock;

    public ReplacePortfolioEducationHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(ReplacePortfolioEducationCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioEducationCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ReplacePortfolioEducationCommand c)
    {
        var entries = Mapping.All(c.Entries, dto =>
        {
            var period = DateRange.Create(dto.Start, dto.End);
            return period.IsFailure
                ? Result<EducationEntry>.Fail(period.Error)
                : EducationEntry.Create(dto.Institution, dto.Program, period.Value, dto.Description,
                    Fields(dto.DisciplineIds), dto.LogoId is null ? null : new MediaId(dto.LogoId.Value));
        });
        if (entries.IsFailure) return entries;

        return portfolio.ReplaceEducation(entries.Value, _clock);
    }

    /// <summary>The practices an entry is filed under, as ids. Absent is unattributed.</summary>
    private static IReadOnlyList<DisciplineId> Fields(IReadOnlyList<Guid>? ids) =>
        (ids ?? Array.Empty<Guid>()).Select(d => new DisciplineId(d)).ToList();

}
