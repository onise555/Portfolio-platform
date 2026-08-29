using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed class SoftwareProject : WorkItem
{
#pragma warning disable CS8618 // EF Core materialization
    private SoftwareProject() { }
#pragma warning restore CS8618

    private readonly List<TechnologyId> _tech = new();

    private SoftwareProject(WorkItemId id, PortfolioId portfolioId, string title, string summary, Slug slug, DateRange period)
        : base(id, portfolioId, WorkKind.Software, title, summary, slug, period) { }

    public WebUrl? RepositoryUrl { get; private set; }
    public WebUrl? LiveUrl { get; private set; }
    public IReadOnlyList<TechnologyId> TechStack => _tech;

    public static Result<SoftwareProject> Create(
        PortfolioId portfolioId, string title, string summary, Slug slug, DateRange period,
        IReadOnlyList<TechnologyId>? techStack = null, WebUrl? repositoryUrl = null, WebUrl? liveUrl = null)
    {
        var basics = ValidateBasics(title, summary);
        if (basics.IsFailure) return Result<SoftwareProject>.Fail(basics.Error);

        var tech = techStack ?? Array.Empty<TechnologyId>();
        if (tech.Distinct().Count() != tech.Count)
            return Result<SoftwareProject>.Fail(new Error("work.tech_duplicate", "Tech stack entries must be unique."));

        var item = new SoftwareProject(WorkItemId.New(), portfolioId, title.Trim(), summary.Trim(), slug, period)
        {
            RepositoryUrl = repositoryUrl,
            LiveUrl = liveUrl
        };
        item._tech.AddRange(tech);
        return Result<SoftwareProject>.Ok(item);
    }

    public Result UpdateLinks(WebUrl? repositoryUrl, WebUrl? liveUrl)
    {
        RepositoryUrl = repositoryUrl;
        LiveUrl = liveUrl;
        return Result.Ok();
    }

    public Result ReplaceTechStack(IReadOnlyList<TechnologyId> techStack)
    {
        if (techStack.Distinct().Count() != techStack.Count)
            return Result.Fail(new Error("work.tech_duplicate", "Tech stack entries must be unique."));
        var copy = techStack.ToList();
        _tech.Clear();
        _tech.AddRange(copy);
        return Result.Ok();
    }
}
