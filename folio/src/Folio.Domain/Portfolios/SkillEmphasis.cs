using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

/// <summary>
/// One technology the owner puts forward on purpose, with the disciplines it was practised in and
/// the work that proves it.
///
/// <para>A technology named once is filed under whatever the reader already believes the portfolio
/// is. "C#" appears a single time and reads as backend, even though the same language runs the
/// Unity game, so <see cref="Disciplines"/> states where a skill was actually used instead of
/// leaving it to be inferred. Naming them is what stops a recruiter filing the whole portfolio
/// under one of them.</para>
///
/// <para><see cref="Evidence"/> is the other half of that argument. A tier and a level are
/// self-assessment; work that used the technology is not. Both lists stay optional, because a
/// skill worth listing is not always a skill with a shippable artefact behind it, and both are
/// capped at five: a skill claimed across six disciplines is a skill claimed everywhere, which
/// tells a reader nothing.</para>
/// </summary>
public sealed record SkillEmphasis
{
    public const int MaxDisciplines = 5;
    public const int MaxEvidence = 5;

    private SkillEmphasis(
        TechnologyId technology, SkillTier tier, string? note, SkillLevel? level,
        IReadOnlyList<DisciplineId> disciplines, IReadOnlyList<WorkItemId> evidence)
    {
        Technology = technology;
        Tier = tier;
        Note = note;
        Level = level;
        Disciplines = disciplines;
        Evidence = evidence;
    }

    public TechnologyId Technology { get; private init; }

    /// <summary>The same emphasis on another technology, for a taxonomy merge.</summary>
    public SkillEmphasis WithTechnology(TechnologyId from, TechnologyId into) =>
        Technology == from ? this with { Technology = into } : this;

    public SkillTier Tier { get; }
    public string? Note { get; }
    public SkillLevel? Level { get; }

    /// <summary>
    /// The fields of practice this skill was proved in. Empty means unattributed, not universal.
    /// </summary>
    public IReadOnlyList<DisciplineId> Disciplines { get; private init; }

    /// <summary>The same entry with one discipline swapped for another, for a taxonomy merge.</summary>
    public SkillEmphasis WithDiscipline(DisciplineId from, DisciplineId into) =>
        Disciplines.Contains(from) ? this with { Disciplines = Repoint.Ids(Disciplines, from, into) } : this;


    /// <summary>
    /// Work items that used this technology. This is the part a reader can check.
    /// </summary>
    public IReadOnlyList<WorkItemId> Evidence { get; }

    public static Result<SkillEmphasis> Create(
        TechnologyId technology, SkillTier tier, string? note = null, SkillLevel? level = null,
        IReadOnlyList<DisciplineId>? disciplines = null, IReadOnlyList<WorkItemId>? evidence = null)
    {
        if (note is { Length: > 200 })
            return Result<SkillEmphasis>.Fail(new Error("skill.note_long", "Skill note exceeds 200 characters."));

        var fields = disciplines ?? Array.Empty<DisciplineId>();
        if (fields.Count > MaxDisciplines)
            return Result<SkillEmphasis>.Fail(new Error("skill.disciplines_limit",
                $"A skill can be attributed to at most {MaxDisciplines} disciplines."));
        if (fields.Distinct().Count() != fields.Count)
            return Result<SkillEmphasis>.Fail(new Error("skill.disciplines_duplicate",
                "Disciplines must be unique."));

        // Repeating one work item does not make a skill twice as proved, it only makes the
        // evidence list longer, so the same item counts once or not at all.
        var proof = evidence ?? Array.Empty<WorkItemId>();
        if (proof.Count > MaxEvidence)
            return Result<SkillEmphasis>.Fail(new Error("skill.evidence_limit",
                $"A skill can cite at most {MaxEvidence} pieces of evidence."));
        if (proof.Distinct().Count() != proof.Count)
            return Result<SkillEmphasis>.Fail(new Error("skill.evidence_duplicate",
                "Evidence items must be unique."));

        // BUILD-PLAN M13 and M22 both name this, and it is the invariant the Evidence field exists
        // for. Learning through Proficient are honest self-assessment and cost a reader nothing to
        // discount. Advanced and Expert are the two that carry weight in a hiring conversation, so
        // they are the two that have to point at work: a claim at that level with nothing behind
        // it is exactly the claim a reader has no way to check and every reason to distrust.
        if (level is SkillLevel.Advanced or SkillLevel.Expert && proof.Count == 0)
            return Result<SkillEmphasis>.Fail(new Error("skill.evidence_required",
                $"A skill claimed at {level} must cite at least one piece of work that used it."));

        return Result<SkillEmphasis>.Ok(new SkillEmphasis(
            technology, tier, note?.Trim(), level, fields.ToList(), proof.ToList()));
    }
}
