using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed class DesignWork : WorkItem
{
#pragma warning disable CS8618 // EF Core materialization
    private DesignWork() { }
#pragma warning restore CS8618

    private readonly List<MediaId> _gallery = new();
    private readonly List<ToolId> _tools = new();

    private DesignWork(WorkItemId id, PortfolioId portfolioId, string title, string summary, Slug slug, DateRange period)
        : base(id, portfolioId, WorkKind.Design, title, summary, slug, period) { }

    public DesignDiscipline Discipline { get; private set; }
    public ClientRef? Client { get; private set; }
    public IReadOnlyList<MediaId> Gallery => _gallery;
    public IReadOnlyList<ToolId> Tools => _tools;

    public static Result<DesignWork> Create(
        PortfolioId portfolioId, string title, string summary, Slug slug, DateRange period,
        DesignDiscipline discipline, IReadOnlyList<MediaId>? gallery = null, IReadOnlyList<ToolId>? tools = null,
        ClientRef? client = null)
    {
        var basics = ValidateBasics(title, summary);
        if (basics.IsFailure) return Result<DesignWork>.Fail(basics.Error);

        var images = gallery ?? Array.Empty<MediaId>();
        if (images.Distinct().Count() != images.Count)
            return Result<DesignWork>.Fail(new Error("work.gallery_duplicate", "Gallery entries must be unique."));

        var item = new DesignWork(WorkItemId.New(), portfolioId, title.Trim(), summary.Trim(), slug, period)
        {
            Discipline = discipline,
            Client = client
        };
        item._gallery.AddRange(images);
        item._tools.AddRange(tools ?? Array.Empty<ToolId>());
        return Result<DesignWork>.Ok(item);
    }

    public Result UpdateDesign(DesignDiscipline discipline, ClientRef? client)
    {
        Discipline = discipline;
        Client = client;
        return Result.Ok();
    }

    public Result ReplaceGallery(IReadOnlyList<MediaId> gallery)
    {
        if (gallery.Distinct().Count() != gallery.Count)
            return Result.Fail(new Error("work.gallery_duplicate", "Gallery entries must be unique."));

        var copy = gallery.ToList();
        _gallery.Clear();
        _gallery.AddRange(copy);
        return Result.Ok();
    }

    public Result ReplaceTools(IReadOnlyList<ToolId> tools)
    {
        if (tools.Distinct().Count() != tools.Count)
            return Result.Fail(new Error("work.tools_duplicate", "Tools must be unique."));

        var copy = tools.ToList();
        _tools.Clear();
        _tools.AddRange(copy);
        return Result.Ok();
    }
}
