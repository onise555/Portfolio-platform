using Folio.Domain.Common;

namespace Folio.Domain.Work;

public sealed class MediaProduction : WorkItem
{
#pragma warning disable CS8618 // EF Core materialization
    private MediaProduction() { }
#pragma warning restore CS8618

    private readonly List<ToolId> _tools = new();

    private MediaProduction(WorkItemId id, PortfolioId portfolioId, string title, string summary, Slug slug, DateRange period)
        : base(id, portfolioId, WorkKind.Media, title, summary, slug, period) { }

    public MediaId Video { get; private set; }
    public TimeSpan Duration { get; private set; }
    public ProductionRole Role { get; private set; }
    public ClientRef? Client { get; private set; }
    public IReadOnlyList<ToolId> Tools => _tools;

    public static Result<MediaProduction> Create(
        PortfolioId portfolioId, string title, string summary, Slug slug, DateRange period,
        MediaId video, TimeSpan duration, ProductionRole role,
        IReadOnlyList<ToolId>? tools = null, ClientRef? client = null)
    {
        var basics = ValidateBasics(title, summary);
        if (basics.IsFailure) return Result<MediaProduction>.Fail(basics.Error);

        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(4))
            return Result<MediaProduction>.Fail(new Error("work.duration", "Duration must be positive and at most 4 hours."));

        var item = new MediaProduction(WorkItemId.New(), portfolioId, title.Trim(), summary.Trim(), slug, period)
        {
            Video = video,
            Duration = duration,
            Role = role,
            Client = client
        };
        item._tools.AddRange(tools ?? Array.Empty<ToolId>());
        return Result<MediaProduction>.Ok(item);
    }

    public Result UpdateProduction(MediaId video, TimeSpan duration, ProductionRole role, ClientRef? client)
    {
        if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(4))
            return Result.Fail(new Error("work.duration", "Duration must be positive and at most 4 hours."));

        Video = video;
        Duration = duration;
        Role = role;
        Client = client;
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
