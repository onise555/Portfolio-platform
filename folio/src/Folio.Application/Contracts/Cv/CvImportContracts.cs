namespace Folio.Application.Contracts;

/// <summary>
/// What a CV says, read into the shapes the profile already has (SPEC §3.5). A draft: nothing
/// is written until the owner confirms, having corrected what the reading got wrong.
/// </summary>
public sealed record CvImportDraftDto(
    string? FullName, string? Headline, string? Bio, string? Location,
    IReadOnlyList<ExperienceDto> Experience,
    IReadOnlyList<EducationDto> Education,
    IReadOnlyList<CvSkillDraftDto> Skills,
    // "model" when a model read it, "text" when the headings and dates were read by rule.
    string ReadBy,
    IReadOnlyList<string> Warnings);

/// <summary>A skill by name; it becomes a technology on confirm, created if the taxonomy lacks it.</summary>
public sealed record CvSkillDraftDto(string Name, string Tier = "Secondary", string? Level = null);

/// <summary>What confirming wrote, so the owner can say what was done.</summary>
public sealed record CvImportResultDto(
    bool ProfileUpdated, int Experience, int Education, int Skills, int TechnologiesCreated);
