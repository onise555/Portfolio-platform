using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record EducationEntry
{
    private EducationEntry(string institution, string program, DateRange period, string? description)
    {
        Institution = institution;
        Program = program;
        Period = period;
        Description = description;
    }

    public string Institution { get; }
    public string Program { get; }
    public DateRange Period { get; }
    public string? Description { get; }

    public static Result<EducationEntry> Create(string institution, string program, DateRange period, string? description = null)
    {
        if (string.IsNullOrWhiteSpace(institution) || institution.Trim().Length > 120 ||
            string.IsNullOrWhiteSpace(program) || program.Trim().Length > 120)
            return Result<EducationEntry>.Fail(new Error("education.fields",
                "Institution and program are required (max 120 chars each)."));
        if (description is { Length: > 300 })
            return Result<EducationEntry>.Fail(new Error("education.description", "Description exceeds 300 characters."));
        return Result<EducationEntry>.Ok(new EducationEntry(
            institution.Trim(), program.Trim(), period, description?.Trim()));
    }
}
