using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record LanguageSkill
{
    private LanguageSkill(string name, LanguageProficiency proficiency)
    {
        Name = name;
        Proficiency = proficiency;
    }

    public string Name { get; }
    public LanguageProficiency Proficiency { get; }

    public static Result<LanguageSkill> Create(string name, LanguageProficiency proficiency)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 40)
            return Result<LanguageSkill>.Fail(new Error("language.name", "Language name is required (max 40 chars)."));
        return Result<LanguageSkill>.Ok(new LanguageSkill(name.Trim(), proficiency));
    }
}
