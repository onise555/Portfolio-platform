using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

/// <summary>
/// Who the CV is for. One dataset, three audiences: a recruiter wants one page of results and
/// dates, an engineer wants depth and repositories, a client wants outcomes and media. Lived in
/// the application until the owner could shape each CV, which made it a fact about the
/// portfolio and so a domain concept.
/// </summary>
public enum CvLens { Recruiter, Engineer, Client }

/// <summary>The parts a CV is made of, each one switchable and orderable by the owner.</summary>
public enum CvSection { Summary, Experience, Projects, Education, Certificates, Skills, Languages, Awards }

/// <summary>One part of a CV: whether it is printed, in the position it holds in the list.</summary>
public sealed record CvSectionSetting(CvSection Section, bool Visible);

/// <summary>
/// How one lens's CV is shaped. The site decides what the CV <em>says</em> from the same records
/// the pages read; this decides what it <em>shows</em>: a headline written for this reader, the
/// parts and their order, the pieces to put forward, and whether the PDF rides along with the
/// first answer to a request. Nothing here can put a word on the CV that is not on the site.
/// </summary>
public sealed record CvLensSettings
{
    public const int MaxHeadline = 120;
    public const int MaxProjects = 8;

    private CvLensSettings(
        string? headline, IReadOnlyList<CvSectionSetting> sections,
        IReadOnlyList<WorkItemId> projects, bool attachPdfToFirstAnswer)
    {
        Headline = headline;
        Sections = sections;
        Projects = projects;
        AttachPdfToFirstAnswer = attachPdfToFirstAnswer;
    }

    /// <summary>A headline for this reader; null means the profile's own.</summary>
    public string? Headline { get; }

    /// <summary>Every <see cref="CvSection"/> exactly once, in the order it is printed.</summary>
    public IReadOnlyList<CvSectionSetting> Sections { get; }

    /// <summary>The pieces to put forward, in order; empty means the lens makes its own cut.</summary>
    public IReadOnlyList<WorkItemId> Projects { get; }

    public bool AttachPdfToFirstAnswer { get; }

    /// <summary>The order the pages print in, everything on. What a CV is until the owner says otherwise.</summary>
    public static CvLensSettings Default { get; } = new(null,
        Enum.GetValues<CvSection>().Select(s => new CvSectionSetting(s, true)).ToList(),
        Array.Empty<WorkItemId>(), false);

    public static Result<CvLensSettings> Create(
        string? headline = null,
        IReadOnlyList<CvSectionSetting>? sections = null,
        IReadOnlyList<WorkItemId>? projects = null,
        bool attachPdfToFirstAnswer = false)
    {
        var title = string.IsNullOrWhiteSpace(headline) ? null : headline.Trim();
        if (title is not null && title.Length > MaxHeadline)
            return Fail(new Error("cv.headline", $"A CV headline is at most {MaxHeadline} chars."));

        // Every part exactly once: a list that drops one would hide it with no switch to find,
        // and a list that repeats one would print it twice.
        var parts = sections is null || sections.Count == 0 ? Default.Sections : sections;
        var kinds = parts.Select(p => p.Section).ToList();
        if (kinds.Count != Enum.GetValues<CvSection>().Length || kinds.Distinct().Count() != kinds.Count)
            return Fail(new Error("cv.sections", "The CV lists every section exactly once, in the order it prints."));

        var chosen = projects ?? Array.Empty<WorkItemId>();
        if (chosen.Count > MaxProjects)
            return Fail(new Error("cv.projects", $"At most {MaxProjects} pieces on a CV."));
        if (chosen.Distinct().Count() != chosen.Count)
            return Fail(new Error("cv.projects_duplicate", "A piece appears on a CV once."));

        return Result<CvLensSettings>.Ok(new CvLensSettings(title, parts.ToList(), chosen.ToList(), attachPdfToFirstAnswer));
    }

    private static Result<CvLensSettings> Fail(Error error) => Result<CvLensSettings>.Fail(error);
}

/// <summary>
/// The CV settings of a portfolio, one per lens, each falling back to <see cref="CvLensSettings.Default"/>
/// until the owner shapes it. Immutable: a change is a new value with one lens replaced, which is
/// what lets the portfolio keep it as a single JSON column with no ordering to maintain.
/// </summary>
public sealed record CvSettings
{
    private readonly IReadOnlyDictionary<CvLens, CvLensSettings> _byLens;

    private CvSettings(IReadOnlyDictionary<CvLens, CvLensSettings> byLens) => _byLens = byLens;

    public static CvSettings Default { get; } = new(new Dictionary<CvLens, CvLensSettings>());

    /// <summary>The lenses the owner has shaped; a lens absent here reads as the default.</summary>
    public IReadOnlyDictionary<CvLens, CvLensSettings> Shaped => _byLens;

    public CvLensSettings For(CvLens lens) =>
        _byLens.TryGetValue(lens, out var settings) ? settings : CvLensSettings.Default;

    public CvSettings With(CvLens lens, CvLensSettings settings)
    {
        var next = new Dictionary<CvLens, CvLensSettings>(_byLens) { [lens] = settings };
        return new CvSettings(next);
    }

    public static CvSettings Of(IEnumerable<KeyValuePair<CvLens, CvLensSettings>> shaped) =>
        new(shaped.ToDictionary(p => p.Key, p => p.Value));
}
