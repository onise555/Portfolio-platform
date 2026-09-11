using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Work;

/// <summary>
/// The depth panels — BUILD-PLAN U8, specified in ARCHITECTURE 03.
///
/// <para>A storyboard's board, a game's systems and its playable build each live behind their own
/// request rather than inside the case study, and the reason 03 gives is a measurement rather than
/// a preference: a sixty-panel board carries a slugline, an action line, dialogue, a camera note, a
/// lens, a duration and two media ids per panel, which roughly doubles the page — for a view most
/// readers never open. The case study now carries the count and the system names, which is what a
/// reader needs to decide whether to open it, and these routes carry the rest.</para>
///
/// <para>All three answer only for a published item on a published portfolio, and all three answer
/// <c>work.not_found</c> otherwise, exactly as the case-study read does. A depth route that was
/// more generous than the page it belongs to would be a way to read a draft.</para>
/// </summary>
public static class DepthPaging
{
    /// <summary>
    /// ARCHITECTURE 03 names this number. Twenty-four is a board's worth of thumbnails on a wide
    /// screen and three screens on a phone, and it is the figure the plan asks for by name.
    /// </summary>
    public const int PanelsPerPage = 24;
}

public sealed record GetWorkPanelsQuery(string PortfolioSlug, string WorkSlug, int? Page, int? Size)
    : IQuery<Page<PanelDto>>;

public sealed record GetWorkSystemsQuery(string PortfolioSlug, string WorkSlug)
    : IQuery<IReadOnlyList<SystemNoteDto>>;

/// <summary>What it takes to actually play the thing, and nothing else.</summary>
public sealed record PlayableDto(
    string Status,
    string? PlayableUrl,
    IReadOnlyList<StorePageDto> Stores,
    IReadOnlyList<string> Platforms,
    IReadOnlyList<string> Inputs,
    int? BuildSizeMb,
    string? Playtime);

public sealed record GetWorkPlayQuery(string PortfolioSlug, string WorkSlug) : IQuery<PlayableDto>;

/// <summary>
/// The lookup all three share. Written once because the guard is the interesting part: a depth
/// route is a second door onto the same page, and a second door with a weaker lock is how a draft
/// gets read.
/// </summary>
public abstract class DepthQueryHandler
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IMediaAssetRepository _media;

    protected DepthQueryHandler(IPortfolioRepository portfolios, IWorkItemRepository work, IMediaAssetRepository media)
    {
        _portfolios = portfolios;
        _work = work;
        _media = media;
    }

    /// <summary>The assets behind the ids, keyed for the page or list being built.</summary>
    protected async Task<IReadOnlyDictionary<Guid, MediaRefDto>> Media(IEnumerable<MediaId?> ids, CancellationToken ct)
    {
        var wanted = ids.OfType<MediaId>().ToHashSet();
        var refs = await MediaRefs.Resolve(_media, wanted, ct);
        return refs.ToDictionary(r => r.Id);
    }

    protected async Task<WorkItem?> Published(string portfolioSlug, string workSlug, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(portfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published) return null;

        var item = await _work.GetBySlug(portfolio.Id, workSlug, ct);
        return item is { State: PublicationState.Published } ? item : null;
    }
}

public sealed class GetWorkPanelsHandler
    : DepthQueryHandler, IQueryHandler<GetWorkPanelsQuery, Page<PanelDto>>
{
    public GetWorkPanelsHandler(IPortfolioRepository portfolios, IWorkItemRepository work, IMediaAssetRepository media)
        : base(portfolios, work, media) { }

    public async Task<Result<Page<PanelDto>>> Handle(GetWorkPanelsQuery q, CancellationToken ct)
    {
        var item = await Published(q.PortfolioSlug, q.WorkSlug, ct);
        if (item is null) return Result<Page<PanelDto>>.Fail(ApplicationErrors.WorkNotFound);

        var board = item.Facets.OfType<SequenceFacet>().FirstOrDefault();

        // An item with no board answers an empty page rather than not-found. The page exists; it
        // has nothing on it, and that is a different fact from the case study not existing.
        var panels = board?.Panels.OrderBy(p => p.Order).ToList() ?? new List<Panel>();

        var size = q.Size is > 0 and <= 100 ? q.Size.Value : DepthPaging.PanelsPerPage;
        var page = q.Page is > 0 ? q.Page.Value : 1;

        var window = panels.Skip((page - 1) * size).Take(size).ToList();

        // The media rides with the page, not the item: sixty panels is sixty pictures, and the
        // case study read stopped carrying the panels for exactly that reason.
        var media = await Media(window.SelectMany(p => new MediaId?[] { p.Image, p.DeliveredShot }), ct);

        var slice = window
            .Select(p => new PanelDto(
                p.Order, p.Image.Value, p.ShotNumber,
                p.Slugline, p.Action, p.Dialogue, p.CameraNote,
                p.LensMm, p.DurationMs, p.Out?.ToString(), p.DeliveredShot?.Value,
                media.GetValueOrDefault(p.Image.Value),
                p.DeliveredShot is { } shot ? media.GetValueOrDefault(shot.Value) : null))
            .ToList();

        return Result<Page<PanelDto>>.Ok(new Page<PanelDto>(slice, panels.Count, page, size));
    }
}

public sealed class GetWorkSystemsHandler
    : DepthQueryHandler, IQueryHandler<GetWorkSystemsQuery, IReadOnlyList<SystemNoteDto>>
{
    public GetWorkSystemsHandler(IPortfolioRepository portfolios, IWorkItemRepository work, IMediaAssetRepository media)
        : base(portfolios, work, media) { }

    public async Task<Result<IReadOnlyList<SystemNoteDto>>> Handle(
        GetWorkSystemsQuery q, CancellationToken ct)
    {
        var item = await Published(q.PortfolioSlug, q.WorkSlug, ct);
        if (item is null) return Result<IReadOnlyList<SystemNoteDto>>.Fail(ApplicationErrors.WorkNotFound);

        var game = item.Facets.OfType<GameFacet>().FirstOrDefault();
        var systems = game?.Systems.OrderBy(n => n.Order).ToList() ?? new List<SystemNote>();
        var media = await Media(systems.Select(n => n.Clip), ct);

        var notes = systems
            .Select(n => new SystemNoteDto(
                n.Order, n.Name, n.Problem, n.Approach,
                n.Language, n.Snippet, n.Source?.Value, n.Clip?.Value,
                n.Clip is { } clip ? media.GetValueOrDefault(clip.Value) : null))
            .ToList();

        return Result<IReadOnlyList<SystemNoteDto>>.Ok(notes);
    }
}

public sealed class GetWorkPlayHandler
    : DepthQueryHandler, IQueryHandler<GetWorkPlayQuery, PlayableDto>
{
    public GetWorkPlayHandler(IPortfolioRepository portfolios, IWorkItemRepository work, IMediaAssetRepository media)
        : base(portfolios, work, media) { }

    public async Task<Result<PlayableDto>> Handle(GetWorkPlayQuery q, CancellationToken ct)
    {
        var item = await Published(q.PortfolioSlug, q.WorkSlug, ct);
        if (item is null) return Result<PlayableDto>.Fail(ApplicationErrors.WorkNotFound);

        var game = item.Facets.OfType<GameFacet>().FirstOrDefault();

        // Not-found rather than an empty shape: "play this" is meaningless for a case study that
        // is not a game, and an empty playable would read as a game with nothing to play.
        if (game is null) return Result<PlayableDto>.Fail(ApplicationErrors.WorkNotFound);

        return Result<PlayableDto>.Ok(new PlayableDto(
            game.Status.ToString(),
            game.PlayableUrl?.Value,
            game.Stores.Select(s => new StorePageDto(s.Store.ToString(), s.Url.Value)).ToList(),
            game.Platforms.Select(p => p.ToString()).ToList(),
            game.Inputs.Select(i => i.ToString()).ToList(),
            game.BuildSizeMb,
            game.Playtime));
    }
}
