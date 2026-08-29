using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Domain.Portfolios;

public sealed record SkillEmphasis
{
    private SkillEmphasis(TechnologyId technology, SkillTier tier, string? note, SkillLevel? level)
    {
        Technology = technology;
        Tier = tier;
        Note = note;
        Level = level;
    }

    public TechnologyId Technology { get; }
    public SkillTier Tier { get; }
    public string? Note { get; }
    public SkillLevel? Level { get; }

    public static Result<SkillEmphasis> Create(TechnologyId technology, SkillTier tier, string? note = null, SkillLevel? level = null)
    {
        if (note is { Length: > 200 })
            return Result<SkillEmphasis>.Fail(new Error("skill.note_long", "Skill note exceeds 200 characters."));
        return Result<SkillEmphasis>.Ok(new SkillEmphasis(technology, tier, note?.Trim(), level));
    }
}
