using Folio.Domain.Common;

namespace Folio.Domain.Work.Facets;

/// <summary>
/// What a game-development audience asks about a project: what it was built in, where it can be
/// played, how big the team was, and what shape the work is actually in.
///
/// <para>Scale honesty is enforced rather than encouraged. <see cref="Status"/> is required, so a
/// jam entry cannot be presented as a shipped title by omission; <see cref="MyRole"/> becomes
/// required once the team was larger than one, so shared work cannot read as solo work by
/// leaving a field blank. Those are the two claims a portfolio is most tempted to overstate,
/// which is why they are invariants and not conventions.</para>
/// </summary>
public sealed record GameFacet : WorkFacet
{
    public const int MaxEngine = 40;
    public const int MaxEngineVersion = 20;
    public const int MaxGenre = 40;
    public const int MaxRole = 120;
    public const int MaxJamName = 80;
    public const int MaxShortNote = 40;
    public const int MaxSystems = 12;

    private GameFacet(
        string engine, string? engineVersion, string? renderPipeline,
        IReadOnlyList<Platform> platforms, IReadOnlyList<InputMethod> inputs, string? genre,
        ReleaseStatus status, WebUrl? playableUrl, IReadOnlyList<StorePage> stores,
        int? teamSize, string? myRole, string? jamName, string? jamPlacement,
        int? buildSizeMb, string? playtime, IReadOnlyList<SystemNote> systems,
        MediaId? trailer)
    {
        Trailer = trailer;
        Engine = engine;
        EngineVersion = engineVersion;
        RenderPipeline = renderPipeline;
        Platforms = platforms;
        Inputs = inputs;
        Genre = genre;
        Status = status;
        PlayableUrl = playableUrl;
        Stores = stores;
        TeamSize = teamSize;
        MyRole = myRole;
        JamName = jamName;
        JamPlacement = jamPlacement;
        BuildSizeMb = buildSizeMb;
        Playtime = playtime;
        Systems = systems;
    }

    public override FacetKind Kind => FacetKind.Game;

    public string Engine { get; }
    public string? EngineVersion { get; }
    public string? RenderPipeline { get; }
    public IReadOnlyList<Platform> Platforms { get; }
    public IReadOnlyList<InputMethod> Inputs { get; }
    public string? Genre { get; }
    public ReleaseStatus Status { get; }
    public WebUrl? PlayableUrl { get; }
    public IReadOnlyList<StorePage> Stores { get; }
    public int? TeamSize { get; }
    public string? MyRole { get; }
    public string? JamName { get; }
    public string? JamPlacement { get; }
    public int? BuildSizeMb { get; }
    public string? Playtime { get; }
    public IReadOnlyList<SystemNote> Systems { get; }

    /// <summary>
    /// The trailer, as a clip held here. A game page opens on moving footage the way a film page
    /// does, and nothing on this facet could carry it: <see cref="PlayableUrl"/> is where to play,
    /// a store page is where to buy, and a system note's clip shows one mechanic, not the game.
    /// Optional, because a prototype has no trailer and is still worth a page.
    /// </summary>
    public MediaId? Trailer { get; }

    public static Result<GameFacet> Create(
        string engine,
        IReadOnlyList<Platform> platforms,
        ReleaseStatus status,
        string? engineVersion = null,
        string? renderPipeline = null,
        IReadOnlyList<InputMethod>? inputs = null,
        string? genre = null,
        WebUrl? playableUrl = null,
        IReadOnlyList<StorePage>? stores = null,
        int? teamSize = null,
        string? myRole = null,
        string? jamName = null,
        string? jamPlacement = null,
        int? buildSizeMb = null,
        string? playtime = null,
        IReadOnlyList<SystemNote>? systems = null,
        MediaId? trailer = null)
    {
        if (string.IsNullOrWhiteSpace(engine) || engine.Trim().Length > MaxEngine)
            return Fail(new Error("facet.engine", $"Engine is required (max {MaxEngine} chars)."));

        if (engineVersion is not null && engineVersion.Trim().Length > MaxEngineVersion)
            return Fail(new Error("facet.engine_version", $"Engine version is at most {MaxEngineVersion} chars."));

        if (renderPipeline is not null && renderPipeline.Trim().Length > MaxShortNote)
            return Fail(new Error("facet.render_pipeline", $"Render pipeline is at most {MaxShortNote} chars."));

        if (platforms.Count == 0)
            return Fail(new Error("facet.platforms", "At least one platform is required."));
        if (platforms.Distinct().Count() != platforms.Count)
            return Fail(new Error("facet.platforms_duplicate", "Platforms must be unique."));

        var inputMethods = inputs ?? Array.Empty<InputMethod>();
        if (inputMethods.Distinct().Count() != inputMethods.Count)
            return Fail(new Error("facet.inputs_duplicate", "Input methods must be unique."));

        if (genre is not null && genre.Trim().Length > MaxGenre)
            return Fail(new Error("facet.genre", $"Genre is at most {MaxGenre} chars."));

        var storePages = stores ?? Array.Empty<StorePage>();
        if (storePages.Select(s => s.Store).Distinct().Count() != storePages.Count)
            return Fail(new Error("facet.stores_duplicate", "Each storefront may appear once."));

        // ARCHITECTURE owns the invariants, and it says a released game needs somewhere to go:
        // either it can be played here or it is sold somewhere. FIELD-REFERENCE names only
        // PlayableUrl, which would be wrong for a title that shipped on Steam.
        if (status == ReleaseStatus.Released && playableUrl is null && storePages.Count == 0)
            return Fail(new Error("facet.release_unreachable",
                "A released game needs a playable URL or at least one store page."));

        if (teamSize is not null and (< 1 or > 500))
            return Fail(new Error("facet.team_size", "Team size must be between 1 and 500."));

        if (myRole is not null && myRole.Trim().Length > MaxRole)
            return Fail(new Error("facet.role", $"Role is at most {MaxRole} chars."));

        // Work done by a team is credited as work done by a team. Silence is not an option once
        // the team was larger than one, because silence reads as solo.
        if (teamSize > 1 && string.IsNullOrWhiteSpace(myRole))
            return Fail(new Error("facet.role_required", "A team of more than one requires your role."));

        if (jamName is not null && jamName.Trim().Length > MaxJamName)
            return Fail(new Error("facet.jam_name", $"Jam name is at most {MaxJamName} chars."));

        if (status == ReleaseStatus.GameJam && string.IsNullOrWhiteSpace(jamName))
            return Fail(new Error("facet.jam_name_required", "A jam entry must name the jam."));

        if (jamPlacement is not null && jamPlacement.Trim().Length > MaxShortNote)
            return Fail(new Error("facet.jam_placement", $"Jam placement is at most {MaxShortNote} chars."));

        if (buildSizeMb is not null and (< 1 or > 4000))
            return Fail(new Error("facet.build_size", "Build size must be between 1 and 4000 MB."));

        if (playtime is not null && playtime.Trim().Length > MaxShortNote)
            return Fail(new Error("facet.playtime", $"Playtime is at most {MaxShortNote} chars."));

        var notes = (systems ?? Array.Empty<SystemNote>()).OrderBy(s => s.Order).ToList();
        if (notes.Count > MaxSystems)
            return Fail(new Error("facet.systems", $"At most {MaxSystems} system notes."));
        for (var i = 0; i < notes.Count; i++)
        {
            if (notes[i].Order != i)
                return Fail(new Error("facet.systems_order",
                    "System note orders must be contiguous starting at 0."));
        }

        return Result<GameFacet>.Ok(new GameFacet(
            engine.Trim(),
            Clean(engineVersion), Clean(renderPipeline),
            platforms.ToList(), inputMethods.ToList(), Clean(genre),
            status, playableUrl, storePages.ToList(),
            teamSize, Clean(myRole), Clean(jamName), Clean(jamPlacement),
            buildSizeMb, Clean(playtime), notes, trailer));
    }

    private static Result<GameFacet> Fail(Error error) => Result<GameFacet>.Fail(error);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
