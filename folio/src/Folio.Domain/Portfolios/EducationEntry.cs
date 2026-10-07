using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record EducationEntry
{
    public const int MaxDisciplines = 5;

    private EducationEntry(string institution, string program, DateRange period, string? description,
        IReadOnlyList<DisciplineId> disciplines, MediaId? logo)
    {
        Institution = institution;
        Program = program;
        Period = period;
        Description = description;
        Disciplines = disciplines;
        Logo = logo;
    }

    public string Institution { get; }
    public string Program { get; }
    public DateRange Period { get; }
    public string? Description { get; }

    /// <summary>The school's mark, from the owner's media library, for the tile beside the
    /// row. Optional: without it the page shows the institution's initial.</summary>
    public MediaId? Logo { get; }

    /// <summary>The practices this qualifies. Empty means unattributed, not universal -
    /// the same reading a skill's and a job's carry.</summary>
    public IReadOnlyList<DisciplineId> Disciplines { get; private init; }

    /// <summary>The same entry with one discipline swapped for another, for a taxonomy merge.</summary>
    public EducationEntry WithDiscipline(DisciplineId from, DisciplineId into) =>
        Disciplines.Contains(from) ? this with { Disciplines = Repoint.Ids(Disciplines, from, into) } : this;


    public static Result<EducationEntry> Create(string institution, string program, DateRange period, string? description = null,
        IReadOnlyList<DisciplineId>? disciplines = null, MediaId? logo = null)
    {
        if (string.IsNullOrWhiteSpace(institution) || institution.Trim().Length > 120 ||
            string.IsNullOrWhiteSpace(program) || program.Trim().Length > 120)
            return Result<EducationEntry>.Fail(new Error("education.fields",
                "Institution and program are required (max 120 chars each)."));
        if (description is { Length: > 300 })
            return Result<EducationEntry>.Fail(new Error("education.description", "Description exceeds 300 characters."));
        var fields = disciplines ?? Array.Empty<DisciplineId>();
        if (fields.Count > MaxDisciplines)
            return Result<EducationEntry>.Fail(new Error("education.disciplines_limit",
                $"At most {MaxDisciplines} disciplines can be named."));
        if (fields.Distinct().Count() != fields.Count)
            return Result<EducationEntry>.Fail(new Error("education.disciplines_duplicate",
                "Disciplines must be unique."));

        return Result<EducationEntry>.Ok(new EducationEntry(
            institution.Trim(), program.Trim(), period, description?.Trim(), fields.ToList(), logo));
    }
}
