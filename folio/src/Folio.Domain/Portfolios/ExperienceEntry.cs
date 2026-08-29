using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record ExperienceEntry
{
    private ExperienceEntry(
        string role, string company, DateRange period, string? summary,
        EmploymentType type, IReadOnlyList<string> highlights, WebUrl? companyUrl)
    {
        Role = role;
        Company = company;
        Period = period;
        Summary = summary;
        Type = type;
        Highlights = highlights;
        CompanyUrl = companyUrl;
    }

    public string Role { get; }
    public string Company { get; }
    public DateRange Period { get; }
    public string? Summary { get; }
    public EmploymentType Type { get; }
    public IReadOnlyList<string> Highlights { get; }
    public WebUrl? CompanyUrl { get; }

    public static Result<ExperienceEntry> Create(
        string role, string company, DateRange period, string? summary = null,
        EmploymentType type = EmploymentType.FullTime,
        IReadOnlyList<string>? highlights = null, WebUrl? companyUrl = null)
    {
        if (string.IsNullOrWhiteSpace(role) || role.Trim().Length > 100 ||
            string.IsNullOrWhiteSpace(company) || company.Trim().Length > 100)
            return Result<ExperienceEntry>.Fail(new Error("experience.fields",
                "Role and company are required (max 100 chars each)."));
        if (summary is { Length: > 500 })
            return Result<ExperienceEntry>.Fail(new Error("experience.summary_long", "Summary exceeds 500 characters."));

        var points = highlights ?? Array.Empty<string>();
        if (points.Count > 8 || points.Any(h => string.IsNullOrWhiteSpace(h) || h.Trim().Length > 200))
            return Result<ExperienceEntry>.Fail(new Error("experience.highlights",
                "Up to 8 highlights, each non-blank and at most 200 characters."));

        return Result<ExperienceEntry>.Ok(new ExperienceEntry(
            role.Trim(), company.Trim(), period, summary?.Trim(), type,
            points.Select(h => h.Trim()).ToList(), companyUrl));
    }
}
