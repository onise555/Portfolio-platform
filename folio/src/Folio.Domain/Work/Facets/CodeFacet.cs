using Folio.Domain.Common;

namespace Folio.Domain.Work.Facets;

/// <summary>
/// Repository statistics. Entered by hand or filled from CI, and deliberately excluding lines of
/// code: it measures typing, not engineering, and a portfolio that reports it invites the reader
/// to compare the wrong number.
/// </summary>
public sealed record RepoStats(
    int Stars,
    int Forks,
    string? PrimaryLanguage,
    DateOnly? LastCommit,
    int? TestCount,
    int? GuardrailCount);

/// <summary>
/// What an engineering audience asks: what it is built with, where the source is, and whether it
/// is verified.
///
/// <para>Having this facet does not make the item engineering work. A game has source code and
/// still belongs to games; the discipline an item is filed under is recorded separately, and
/// conflating the two is exactly what would surface Unity projects in a backend listing.</para>
/// </summary>
public sealed record CodeFacet : WorkFacet
{
    public const int MaxTechStack = 20;
    public const int MaxRole = 120;

    private CodeFacet(
        IReadOnlyList<TechnologyId> techStack, WebUrl? repository, WebUrl? live, WebUrl? package,
        string? myRole, int? teamSize, RepoStats? stats)
    {
        TechStack = techStack;
        Repository = repository;
        Live = live;
        Package = package;
        MyRole = myRole;
        TeamSize = teamSize;
        Stats = stats;
    }

    public override FacetKind Kind => FacetKind.Code;

    public IReadOnlyList<TechnologyId> TechStack { get; private init; }

    /// <summary>The same facet with one technology swapped for another, for a taxonomy merge.</summary>
    public CodeFacet WithTechnology(TechnologyId from, TechnologyId into) =>
        TechStack.Contains(from) ? this with { TechStack = Repoint.Ids(TechStack, from, into) } : this;

    public WebUrl? Repository { get; }
    public WebUrl? Live { get; }
    public WebUrl? Package { get; }
    public string? MyRole { get; }
    public int? TeamSize { get; }
    public RepoStats? Stats { get; }

    public static Result<CodeFacet> Create(
        IReadOnlyList<TechnologyId> techStack,
        WebUrl? repository = null,
        WebUrl? live = null,
        WebUrl? package = null,
        string? myRole = null,
        int? teamSize = null,
        RepoStats? stats = null)
    {
        if (techStack.Count == 0)
            return Fail(new Error("facet.tech_stack", "At least one technology is required."));
        if (techStack.Count > MaxTechStack)
            return Fail(new Error("facet.tech_stack", $"At most {MaxTechStack} technologies."));
        if (techStack.Distinct().Count() != techStack.Count)
            return Fail(new Error("facet.tech_duplicate", "Tech stack entries must be unique."));

        if (myRole is not null && myRole.Trim().Length > MaxRole)
            return Fail(new Error("facet.role", $"Role is at most {MaxRole} chars."));

        if (teamSize is not null and (< 1 or > 500))
            return Fail(new Error("facet.team_size", "Team size must be between 1 and 500."));

        // Same rule as GameFacet, for the same reason: past a team of one, silence reads as solo.
        if (teamSize > 1 && string.IsNullOrWhiteSpace(myRole))
            return Fail(new Error("facet.role_required", "A team of more than one requires your role."));

        if (stats is not null && (stats.Stars < 0 || stats.Forks < 0))
            return Fail(new Error("facet.repo_stats", "Stars and forks cannot be negative."));
        if (stats is not null && (stats.TestCount < 0 || stats.GuardrailCount < 0))
            return Fail(new Error("facet.repo_stats", "Test and guardrail counts cannot be negative."));

        return Result<CodeFacet>.Ok(new CodeFacet(
            techStack.ToList(), repository, live, package,
            string.IsNullOrWhiteSpace(myRole) ? null : myRole.Trim(),
            teamSize, stats));
    }

    private static Result<CodeFacet> Fail(Error error) => Result<CodeFacet>.Fail(error);
}
