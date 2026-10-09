using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ReplacePortfolioProfessionsCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<ProfessionDto> Entries) : ICommand<bool>;

/// <summary>
/// The professions, replaced whole. Every discipline named must exist: a profession built on a
/// discipline that was deleted would show nothing and say nothing, so the ids are checked
/// against the vocabulary before the aggregate sees them.
/// </summary>
public sealed class ReplacePortfolioProfessionsHandler : PortfolioCommandHandler<ReplacePortfolioProfessionsCommand>
{
    private readonly IDisciplineRepository _disciplines;
    private readonly IDateTimeProvider _clock;

    public ReplacePortfolioProfessionsHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions,
        IRequestPreconditions preconditions, IDisciplineRepository disciplines, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions)
    {
        _disciplines = disciplines;
        _clock = clock;
    }

    protected override Guid ActorOf(ReplacePortfolioProfessionsCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioProfessionsCommand c) => c.PortfolioId;

    protected override async Task<Result> ApplyAsync(Portfolio portfolio, ReplacePortfolioProfessionsCommand c, CancellationToken ct)
    {
        var entriesIn = c.Entries ?? Array.Empty<ProfessionDto>();
        var wanted = entriesIn.SelectMany(e => e.DisciplineIds ?? Array.Empty<Guid>()).Distinct()
            .Select(id => new DisciplineId(id)).ToList();
        var known = (await _disciplines.GetByIds(wanted, ct)).Select(d => d.Id).ToHashSet();
        var unknown = wanted.Where(id => !known.Contains(id)).ToList();
        if (unknown.Count > 0)
            return Result.Fail(new Error("profession.discipline_unknown",
                $"No such discipline: {string.Join(", ", unknown.Select(d => d.Value))}."));

        var entries = Mapping.All(entriesIn, dto =>
        {
            var slug = Slug.Create(dto.Slug);
            if (slug.IsFailure) return Result<Profession>.Fail(slug.Error);

            var lens = Mapping.ToOptionalEnum<Domain.Sharing.AudienceLens>(dto.Lens, "profession.lens");
            if (lens.IsFailure) return Result<Profession>.Fail(lens.Error);

            return Profession.Create(slug.Value, dto.Title, dto.Headline,
                (dto.DisciplineIds ?? Array.Empty<Guid>()).Select(d => new DisciplineId(d)).ToList(), dto.IsDefault,
                dto.ShortLabel, lens.Value, dto.Bio);
        });
        if (entries.IsFailure) return entries;

        return portfolio.ReplaceProfessions(entries.Value, _clock);
    }
}
