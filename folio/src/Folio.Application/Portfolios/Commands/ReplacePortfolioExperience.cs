using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ReplacePortfolioExperienceCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<ExperienceDto> Entries) : ICommand<bool>;

public sealed class ReplacePortfolioExperienceHandler : PortfolioCommandHandler<ReplacePortfolioExperienceCommand>
{
    private readonly IDateTimeProvider _clock;

    public ReplacePortfolioExperienceHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(ReplacePortfolioExperienceCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioExperienceCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ReplacePortfolioExperienceCommand c)
    {
        var entries = Mapping.All(c.Entries, dto =>
        {
            var period = DateRange.Create(dto.Start, dto.End);
            if (period.IsFailure) return Result<ExperienceEntry>.Fail(period.Error);

            var type = Mapping.ToEnum<EmploymentType>(dto.Type, "experience.type");
            if (type.IsFailure) return Result<ExperienceEntry>.Fail(type.Error);

            var companyUrl = Mapping.Optional(dto.CompanyUrl, WebUrl.Create);
            if (companyUrl.IsFailure) return Result<ExperienceEntry>.Fail(companyUrl.Error);

            return ExperienceEntry.Create(dto.Role, dto.Company, period.Value, dto.Summary,
                type.Value, dto.Highlights, companyUrl.Value, Fields(dto.DisciplineIds),
                dto.LogoId is null ? null : new MediaId(dto.LogoId.Value), dto.Location,
                (dto.TechnologyIds ?? Array.Empty<Guid>()).Select(t => new TechnologyId(t)).ToList());
        });
        if (entries.IsFailure) return entries;

        return portfolio.ReplaceExperience(entries.Value, _clock);
    }

    /// <summary>The practices an entry is filed under, as ids. Absent is unattributed.</summary>
    private static IReadOnlyList<DisciplineId> Fields(IReadOnlyList<Guid>? ids) =>
        (ids ?? Array.Empty<Guid>()).Select(d => new DisciplineId(d)).ToList();

}
