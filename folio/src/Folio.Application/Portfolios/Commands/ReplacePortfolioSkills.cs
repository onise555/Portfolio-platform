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
    public ReplacePortfolioSkillsHandler(IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(portfolios, uow) { }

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

            return SkillEmphasis.Create(new TechnologyId(dto.TechnologyId), tier.Value, dto.Note, level.Value);
        });
        if (entries.IsFailure) return entries;

        return portfolio.ReplaceSkillEmphases(entries.Value);
    }
}
