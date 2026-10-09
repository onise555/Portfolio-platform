using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

public sealed record ExperienceEntry
{
    private ExperienceEntry(
        string role, string company, DateRange period, string? summary,
        EmploymentType type, IReadOnlyList<string> highlights, WebUrl? companyUrl,
        IReadOnlyList<DisciplineId> disciplines, MediaId? logo, string? location,
        IReadOnlyList<TechnologyId> technologies)
    {
        Role = role;
        Company = company;
        Period = period;
        Summary = summary;
        Type = type;
        Highlights = highlights;
        CompanyUrl = companyUrl;
        Disciplines = disciplines;
        Logo = logo;
        Location = location;
        Technologies = technologies;
    }

    public string Role { get; }
    public string Company { get; }
    public DateRange Period { get; }
    public string? Summary { get; }
    public EmploymentType Type { get; }
    public IReadOnlyList<string> Highlights { get; }
    public WebUrl? CompanyUrl { get; }

    /// <summary>The company's mark, from the owner's media library, for the tile beside the
    /// row. Optional: without it the page shows the company's initial.</summary>
    public MediaId? Logo { get; }

    /// <summary>
    /// The practices this job belongs to. Empty means unattributed, not universal - the same
    /// reading <see cref="SkillEmphasis.Disciplines"/> has, because a reader meeting two lists on
    /// one page cannot be asked to hold two different rules.
    ///
    /// <para>Without it a private link could narrow the work, the skills and the sections and
    /// then print the whole history underneath them. Someone sending backend work to a backend
    /// role still had a film credit sitting in their experience: the filter hid the films and the
    /// CV named them anyway, which is worse than not filtering at all, because the owner believed
    /// it was hidden.</para>
    /// </summary>
    public IReadOnlyList<DisciplineId> Disciplines { get; private init; }

    /// <summary>Where the job was done - "Tbilisi", "Remote" - the third word on the row after the
    /// company and the kind of employment. Optional.</summary>
    public string? Location { get; private init; }

    /// <summary>
    /// The tools the job was done with, from the shared registry, in the owner's order: the tags
    /// under the row on About ("C#, ASP.NET Core, PostgreSQL"). At most <see cref="MaxTechnologies"/>.
    /// </summary>
    public IReadOnlyList<TechnologyId> Technologies { get; private init; }

    /// <summary>The same entry with one technology swapped for another, for a taxonomy merge; a
    /// second mention of the survivor is dropped rather than refused.</summary>
    public ExperienceEntry WithTechnology(TechnologyId from, TechnologyId into) =>
        Technologies.Contains(from)
            ? this with { Technologies = Technologies.Select(t => t == from ? into : t).Distinct().ToList() }
            : this;

    /// <summary>The same entry with one discipline swapped for another, for a taxonomy merge.</summary>
    public ExperienceEntry WithDiscipline(DisciplineId from, DisciplineId into) =>
        Disciplines.Contains(from) ? this with { Disciplines = Repoint.Ids(Disciplines, from, into) } : this;


    /// <summary>Five, like a skill's. An entry claimed across six practices is claimed
    /// everywhere, which tells a reader nothing.</summary>
    public const int MaxDisciplines = 5;

    /// <summary>A row's tags, not its whole stack: past twelve they stop being read.</summary>
    public const int MaxTechnologies = 12;
    public const int MaxLocation = 100;

    public static Result<ExperienceEntry> Create(
        string role, string company, DateRange period, string? summary = null,
        EmploymentType type = EmploymentType.FullTime,
        IReadOnlyList<string>? highlights = null, WebUrl? companyUrl = null,
        IReadOnlyList<DisciplineId>? disciplines = null, MediaId? logo = null, string? location = null,
        IReadOnlyList<TechnologyId>? technologies = null)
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

        var fields = disciplines ?? Array.Empty<DisciplineId>();
        if (fields.Count > MaxDisciplines)
            return Result<ExperienceEntry>.Fail(new Error("experience.disciplines_limit",
                $"At most {MaxDisciplines} disciplines can be named."));
        if (fields.Distinct().Count() != fields.Count)
            return Result<ExperienceEntry>.Fail(new Error("experience.disciplines_duplicate",
                "Disciplines must be unique."));

        var place = string.IsNullOrWhiteSpace(location) ? null : location.Trim();
        if (place is { Length: > MaxLocation })
            return Result<ExperienceEntry>.Fail(new Error("experience.location",
                $"The place is at most {MaxLocation} characters."));

        var tools = technologies ?? Array.Empty<TechnologyId>();
        if (tools.Count > MaxTechnologies)
            return Result<ExperienceEntry>.Fail(new Error("experience.technologies_limit",
                $"At most {MaxTechnologies} technologies can be named."));
        if (tools.Distinct().Count() != tools.Count)
            return Result<ExperienceEntry>.Fail(new Error("experience.technologies_duplicate",
                "Technologies must be unique."));

        return Result<ExperienceEntry>.Ok(new ExperienceEntry(
            role.Trim(), company.Trim(), period, summary?.Trim(), type,
            points.Select(h => h.Trim()).ToList(), companyUrl, fields.ToList(), logo, place, tools.ToList()));
    }
}
