using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ReplacePortfolioSkillsCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<SkillDto> Entries) : ICommand<bool>;

public sealed class ReplacePortfolioSkillsHandler : PortfolioCommandHandler<ReplacePortfolioSkillsCommand>
{
    private readonly IDateTimeProvider _clock;

    public ReplacePortfolioSkillsHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(ReplacePortfolioSkillsCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioSkillsCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ReplacePortfolioSkillsCommand c)
    {
        var entries = Mapping.All(c.Entries, dto =>
        {
            var tier = Mapping.ToEnum<SkillTier>(dto.Tier, "skill.tier");
            if (tier.IsFailure) return Result<SkillEmphasis>.Fail(tier.Error);

            var level = Mapping.ToOptionalEnum<SkillLevel>(dto.Level, "skill.level");
            if (level.IsFailure) return Result<SkillEmphasis>.Fail(level.Error);

            // The attribution travels on the same DTO as the skill, so a client that sets it
            // writes it: a field that could only be read would be one nobody could ever fill in.
            return SkillEmphasis.Create(new TechnologyId(dto.TechnologyId), tier.Value, dto.Note, level.Value,
                (dto.DisciplineIds ?? Array.Empty<Guid>()).Select(d => new DisciplineId(d)).ToList(),
                (dto.Evidence ?? Array.Empty<Guid>()).Select(e => new WorkItemId(e)).ToList());
        });
        if (entries.IsFailure) return entries;

        return portfolio.ReplaceSkillEmphases(entries.Value, _clock);
    }
}
