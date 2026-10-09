using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Infrastructure.Persistence.Json;

/// <summary>
/// The storage shape of a facet, per ADR-16: a discriminator plus one nested record per kind,
/// rather than <see cref="BlockSnap"/>'s single flat record with a nullable field for every
/// member of every branch.
///
/// <para>Blocks can carry that flatness because eight small types share a handful of fields.
/// Facets cannot: <see cref="GameFacet"/> alone has sixteen, and flattening seven of them would
/// give one record roughly forty-five nullable parameters, where every <c>with</c> is a chance to
/// put a value in the wrong slot. Nesting costs one indirection and removes that class of bug.</para>
///
/// <para><c>WhenWritingNull</c> means only the populated branch is written, so a stored payload
/// reads as <c>{"Type":"game","Game":{...}}</c> — <c>JsonStore</c> sets no naming policy, so the
/// property names are the C# ones, and omission reaches inside the branch too. Adding a facet is
/// one record, one field here and one arm in each direction of <see cref="FacetMap"/>.</para>
/// </summary>
public sealed record FacetSnap(
    string Type,
    CodeFacetSnap? Code = null,
    GameFacetSnap? Game = null,
    FilmFacetSnap? Film = null,
    SequenceFacetSnap? Sequence = null,
    GalleryFacetSnap? Gallery = null,
    DesignFacetSnap? Design = null,
    ProvenanceFacetSnap? Provenance = null,
    BoardsFacetSnap? Boards = null);

public sealed record RepoStatsSnap(
    int Stars, int Forks, string? PrimaryLanguage,
    DateOnly? LastCommit, int? TestCount, int? GuardrailCount);

public sealed record CodeFacetSnap(
    IReadOnlyList<Guid> TechStack,
    string? Repository, string? Live, string? Package,
    string? MyRole, int? TeamSize, RepoStatsSnap? Stats);

public sealed record StorePageSnap(Storefront Store, string Url);

public sealed record SystemNoteSnap(
    int Order, string Name, string Problem, string Approach,
    string? Language, string? Snippet, string? Source, Guid? Clip);

public sealed record GameFacetSnap(
    string Engine, string? EngineVersion, string? RenderPipeline,
    IReadOnlyList<Platform> Platforms, IReadOnlyList<InputMethod> Inputs, string? Genre,
    ReleaseStatus Status, string? PlayableUrl, IReadOnlyList<StorePageSnap> Stores,
    int? TeamSize, string? MyRole, string? JamName, string? JamPlacement,
    int? BuildSizeMb, string? Playtime, IReadOnlyList<SystemNoteSnap> Systems,
    Guid? Trailer = null);

/// <summary>
/// A rendered variant of an image. Stored rather than derived because the sizes that exist are a
/// fact about the disk, not a rule: a variant the pipeline never produced must not be offered in a
/// srcset, and only the row can say which ones it produced.
/// </summary>
public sealed record MediaVariantSnap(
    Folio.Domain.Media.MediaVariantFormat Format, int Width, string StorageKey, long Bytes);

/// <summary>An aspect ratio is two integers, and stores as two integers.</summary>
public sealed record AspectSnap(int Width, int Height);

public sealed record FilmFacetSnap(
    Guid? Video, Guid? Poster, TimeSpan? Duration,
    FilmFormat Format, ProductionRole Role,
    string? Client, IReadOnlyList<Guid> Tools, AspectSnap? Aspect,
    string? SpokenLanguage, IReadOnlyList<string> Subtitles, string? ExternalUrl,
    IReadOnlyList<CreditSnap>? Credits = null);

public sealed record CollectionItemSnap(Guid Media, int Order);

public sealed record CreditSnap(CreditRole Role, string Name, string? Attribution, string? Url);

public sealed record PanelSnap(
    int Order, Guid Image, string ShotNumber,
    string? Slugline, string? Action, string? Dialogue, string? CameraNote,
    int? LensMm, int? DurationMs, Transition? Out, Guid? DeliveredShot);

public sealed record SequenceFacetSnap(
    IReadOnlyList<PanelSnap> Panels, AspectSnap Aspect, int? FrameRate, string? BoardNote);

public sealed record GalleryItemSnap(int Order, Guid Media, string? Caption);

public sealed record GalleryFacetSnap(
    IReadOnlyList<GalleryItemSnap> Items, LayoutPrimitive? Layout);

public sealed record BoardItemSnap(int Order, Guid Media, string? Caption);

public sealed record BoardSnap(
    Guid Id, string Title, int Order, bool IsPublic, IReadOnlyList<BoardItemSnap> Items);

public sealed record BoardsFacetSnap(IReadOnlyList<BoardSnap> Boards);

public sealed record DesignFacetSnap(
    Guid Discipline, string? Client,
    IReadOnlyList<Guid> Tools, IReadOnlyList<string> Deliverables);

public sealed record GenerationStepSnap(
    int Order, StepKind Kind, string Model, string? ModelVersion,
    string? Prompt, string? NegativePrompt, long? Seed,
    IReadOnlyList<Guid> References, Guid? Output, int? Iterations,
    bool IsPublic, string? Notes);

public sealed record ProvenanceFacetSnap(
    IReadOnlyList<GenerationStepSnap> Steps, string? Summary);

/// <summary>
/// Translates between the domain facet and its stored shape.
///
/// <para>Rehydration goes back through the domain factory, per ADR-4: a row that no longer
/// satisfies an invariant throws on load instead of entering the system as a valid-looking
/// object. That is the whole reason these snapshots are written by hand rather than handed to
/// EF's <c>ToJson()</c>.</para>
/// </summary>
public static class FacetMap
{
    public static FacetSnap From(WorkFacet facet) => facet switch
    {
        CodeFacet c => new FacetSnap("code", Code: new CodeFacetSnap(
            c.TechStack.Select(t => t.Value).ToList(),
            c.Repository?.Value, c.Live?.Value, c.Package?.Value,
            c.MyRole, c.TeamSize,
            c.Stats is null
                ? null
                : new RepoStatsSnap(c.Stats.Stars, c.Stats.Forks, c.Stats.PrimaryLanguage,
                    c.Stats.LastCommit, c.Stats.TestCount, c.Stats.GuardrailCount))),

        GameFacet g => new FacetSnap("game", Game: new GameFacetSnap(
            g.Engine, g.EngineVersion, g.RenderPipeline,
            g.Platforms.ToList(), g.Inputs.ToList(), g.Genre,
            g.Status, g.PlayableUrl?.Value,
            g.Stores.Select(s => new StorePageSnap(s.Store, s.Url.Value)).ToList(),
            g.TeamSize, g.MyRole, g.JamName, g.JamPlacement,
            g.BuildSizeMb, g.Playtime,
            g.Systems.Select(n => new SystemNoteSnap(
                n.Order, n.Name, n.Problem, n.Approach,
                n.Language, n.Snippet, n.Source?.Value, n.Clip?.Value)).ToList(),
            g.Trailer?.Value)),

        FilmFacet f => new FacetSnap("film", Film: new FilmFacetSnap(
            f.Video?.Value, f.Poster?.Value, f.Duration,
            f.Format, f.Role, f.Client?.Name,
            f.Tools.Select(t => t.Value).ToList(), From(f.Aspect),
            f.SpokenLanguage, f.Subtitles.ToList(), f.ExternalUrl?.Value,
            f.Credits.Select(c => new CreditSnap(c.Role, c.Name, c.Attribution, c.Url?.Value)).ToList())),

        SequenceFacet q => new FacetSnap("sequence", Sequence: new SequenceFacetSnap(
            q.Panels.Select(p => new PanelSnap(
                p.Order, p.Image.Value, p.ShotNumber,
                p.Slugline, p.Action, p.Dialogue, p.CameraNote,
                p.LensMm, p.DurationMs, p.Out, p.DeliveredShot?.Value)).ToList(),
            From(q.Aspect)!, q.FrameRate, q.BoardNote)),

        GalleryFacet l => new FacetSnap("gallery", Gallery: new GalleryFacetSnap(
            l.Items.Select(i => new GalleryItemSnap(i.Order, i.Media.Value, i.Caption)).ToList(),
            l.Layout)),

        DesignFacet d => new FacetSnap("design", Design: new DesignFacetSnap(
            d.Discipline.Value, d.Client?.Name,
            d.Tools.Select(t => t.Value).ToList(), d.Deliverables.ToList())),

        ProvenanceFacet v => new FacetSnap("provenance", Provenance: new ProvenanceFacetSnap(
            v.Steps.Select(t => new GenerationStepSnap(
                t.Order, t.Kind, t.Model, t.ModelVersion,
                t.Prompt, t.NegativePrompt, t.Seed,
                t.References.Select(r => r.Value).ToList(), t.Output?.Value,
                t.Iterations, t.IsPublic, t.Notes)).ToList(),
            v.Summary)),

        BoardsFacet b => new FacetSnap("boards", Boards: new BoardsFacetSnap(
            b.Boards.Select(x => new BoardSnap(
                x.Id, x.Title, x.Order, x.IsPublic,
                x.Items.Select(i => new BoardItemSnap(i.Order, i.Media.Value, i.Caption)).ToList())).ToList())),

        _ => throw new InvalidOperationException($"Unknown facet {facet.GetType().Name}.")
    };

    public static WorkFacet To(FacetSnap s) => s.Type switch
    {
        "code" => ToCode(s.Code ?? throw Missing("code")),
        "game" => ToGame(s.Game ?? throw Missing("game")),
        "film" => ToFilm(s.Film ?? throw Missing("film")),
        "sequence" => ToSequence(s.Sequence ?? throw Missing("sequence")),
        "gallery" => ToGallery(s.Gallery ?? throw Missing("gallery")),
        "design" => ToDesign(s.Design ?? throw Missing("design")),
        "provenance" => ToProvenance(s.Provenance ?? throw Missing("provenance")),
        "boards" => ToBoards(s.Boards ?? throw Missing("boards")),
        _ => throw new InvalidOperationException($"Unknown facet type '{s.Type}'.")
    };

    private static CodeFacet ToCode(CodeFacetSnap c) =>
        CodeFacet.Create(
            c.TechStack.Select(g => new TechnologyId(g)).ToList(),
            Url(c.Repository), Url(c.Live), Url(c.Package),
            c.MyRole, c.TeamSize,
            c.Stats is null
                ? null
                : new RepoStats(c.Stats.Stars, c.Stats.Forks, c.Stats.PrimaryLanguage,
                    c.Stats.LastCommit, c.Stats.TestCount, c.Stats.GuardrailCount)).Value;

    private static GameFacet ToGame(GameFacetSnap g) =>
        GameFacet.Create(
            g.Engine, g.Platforms, g.Status,
            g.EngineVersion, g.RenderPipeline, g.Inputs, g.Genre,
            Url(g.PlayableUrl),
            g.Stores.Select(s => new StorePage(s.Store, WebUrl.Create(s.Url).Value)).ToList(),
            g.TeamSize, g.MyRole, g.JamName, g.JamPlacement,
            g.BuildSizeMb, g.Playtime,
            g.Systems.Select(n => SystemNote.Create(
                n.Order, n.Name, n.Problem, n.Approach,
                n.Language, n.Snippet, Url(n.Source),
                n.Clip is null ? null : new MediaId(n.Clip.Value)).Value).ToList(),
            g.Trailer is null ? null : new MediaId(g.Trailer.Value)).Value;

    private static FilmFacet ToFilm(FilmFacetSnap f) =>
        FilmFacet.Create(
            f.Format, f.Role,
            video: Media(f.Video), poster: Media(f.Poster), duration: f.Duration,
            client: f.Client is null ? null : new ClientRef(f.Client),
            tools: f.Tools.Select(g => new ToolId(g)).ToList(),
            aspect: To(f.Aspect),
            spokenLanguage: f.SpokenLanguage,
            subtitles: f.Subtitles,
            externalUrl: Url(f.ExternalUrl),
            credits: (f.Credits ?? Array.Empty<CreditSnap>())
                .Select(c => Credit.Create(c.Role, c.Name, c.Attribution, Url(c.Url)).Value).ToList()).Value;

    private static SequenceFacet ToSequence(SequenceFacetSnap q) =>
        SequenceFacet.Create(
            q.Panels.Select(p => Panel.Create(
                p.Order, new MediaId(p.Image), p.ShotNumber,
                p.Slugline, p.Action, p.Dialogue, p.CameraNote,
                p.LensMm, p.DurationMs, p.Out, Media(p.DeliveredShot)).Value).ToList(),
            To(q.Aspect)!.Value, q.FrameRate, q.BoardNote).Value;

    private static GalleryFacet ToGallery(GalleryFacetSnap l) =>
        GalleryFacet.Create(
            l.Items.Select(i => GalleryItem.Create(i.Order, new MediaId(i.Media), i.Caption).Value).ToList(),
            l.Layout).Value;

    private static BoardsFacet ToBoards(BoardsFacetSnap b) =>
        BoardsFacet.Create(
            b.Boards.Select(x => Board.Create(
                x.Id, x.Title, x.Order,
                x.Items.Select(i => BoardItem.Create(i.Order, new MediaId(i.Media), i.Caption).Value).ToList(),
                x.IsPublic).Value).ToList()).Value;

    private static DesignFacet ToDesign(DesignFacetSnap d) =>
        DesignFacet.Create(
            new DisciplineId(d.Discipline),
            d.Client is null ? null : new ClientRef(d.Client),
            d.Tools.Select(g => new ToolId(g)).ToList(),
            d.Deliverables).Value;

    private static ProvenanceFacet ToProvenance(ProvenanceFacetSnap v) =>
        ProvenanceFacet.Create(
            v.Steps.Select(t => GenerationStep.Create(
                t.Order, t.Kind, t.Model, t.ModelVersion,
                t.Prompt, t.NegativePrompt, t.Seed,
                t.References.Select(r => new MediaId(r)).ToList(), Media(t.Output),
                t.Iterations, t.IsPublic, t.Notes).Value).ToList(),
            v.Summary).Value;

    private static AspectSnap? From(AspectRatio? aspect) =>
        aspect is { } a ? new AspectSnap(a.Width, a.Height) : null;

    private static AspectRatio? To(AspectSnap? snap) =>
        snap is null ? null : AspectRatio.Create(snap.Width, snap.Height).Value;

    private static MediaId? Media(Guid? id) => id is null ? null : new MediaId(id.Value);

    private static WebUrl? Url(string? raw) => raw is null ? null : WebUrl.Create(raw).Value;

    private static InvalidOperationException Missing(string type) =>
        new($"A facet stored as '{type}' carries no {type} payload.");
}

/// <summary>
/// One transcript line as stored. The role travels as its name rather than its number so a
/// stored conversation stays readable after somebody reorders the enum.
/// </summary>
public sealed record TurnSnap(int Order, string Role, string Text, DateTimeOffset At, List<string>? Citations = null);

public sealed record ActionSnap(string Tool, string Arguments, DateTimeOffset RequestedAt);

public sealed record TranslationSnap(string Language, string Title, string Summary);

public sealed record ProfileTranslationSnap(
    string Language, string? Headline, string? Bio, string? AvailabilityNote,
    Dictionary<string, string>? SectionTitles, Dictionary<string, FaceTranslationSnap>? Faces = null,
    string? ResponseTime = null, string? Location = null);

/// <summary>A face's headline and bio in one language.</summary>
public sealed record FaceTranslationSnap(string? Headline, string? Bio);

/// <summary>A translated page: the blocks ride as the same BlockSnap list the page's own use.</summary>
public sealed record PageTranslationSnap(string Language, string Title, List<BlockSnap> Blocks);

public sealed record ThreadTranslationSnap(string Language, string Title, string Claim);

/// <summary>
/// A notification rule as stored. Enums travel as names so a stored rule stays meaningful after
/// somebody inserts a value in the middle of the enum.
/// </summary>
public sealed record PreferenceSnap(
    string Kind, List<string> Channels, string? QuietFrom, string? QuietTo, string MinimumUrgency);

public sealed record PushSubscriptionSnap(
    Guid Id, string Endpoint, string P256dh, string Auth, DateTimeOffset AddedAt);

/// <summary>
/// The notification settings row's one JSON column, as stored now. It held a bare list of
/// <see cref="PreferenceSnap"/> before the phone and the browsers joined it; the reader still
/// accepts that shape, so no row had to be rewritten.
/// </summary>
public sealed record NotificationDocumentSnap(
    List<PreferenceSnap> Preferences, string? PhoneNumber, List<PushSubscriptionSnap> PushSubscriptions);

/// <summary>
/// A registered authenticator as stored. The binary fields travel base64: JSON has no byte array,
/// and a credential id that went through a string encoding would stop matching on lookup.
/// </summary>
public sealed record PasskeySnap(
    string CredentialId, string PublicKey, uint SignCount,
    Guid AaGuid, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);
