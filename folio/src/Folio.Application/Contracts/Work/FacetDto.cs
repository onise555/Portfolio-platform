namespace Folio.Application.Contracts;

/// <summary>
/// The wire shape of a facet: a discriminator and one nested payload, the same argument as
/// ADR-16 makes for storage. <see cref="BlockDto"/> is flat because eight small block types share
/// a handful of fields; seven facets share almost nothing and carry about a hundred fields
/// between them, so flattening would give one record where every field is optional and no caller
/// could tell which combination is valid.
///
/// <para>Independent of the storage snapshots on purpose. They happen to look alike today, and
/// the moment either the API or the database wants to change without the other, that is the point
/// of the duplication rather than a reason to remove it.</para>
/// </summary>
public sealed record FacetDto(
    string Type,
    CodeFacetDto? Code = null,
    GameFacetDto? Game = null,
    FilmFacetDto? Film = null,
    SequenceFacetDto? Sequence = null,
    GalleryFacetDto? Gallery = null,
    DesignFacetDto? Design = null,
    ProvenanceFacetDto? Provenance = null,
    BoardsFacetDto? Boards = null);

public sealed record RepoStatsDto(
    int Stars, int Forks, string? PrimaryLanguage,
    DateOnly? LastCommit, int? TestCount, int? GuardrailCount);

public sealed record CodeFacetDto(
    IReadOnlyList<Guid> TechnologyIds,
    string? RepositoryUrl = null, string? LiveUrl = null, string? PackageUrl = null,
    string? MyRole = null, int? TeamSize = null, RepoStatsDto? Stats = null);

public sealed record StorePageDto(string Store, string Url);

public sealed record SystemNoteDto(
    int Order, string Name, string Problem, string Approach,
    string? Language = null, string? Snippet = null, string? SourceUrl = null, Guid? ClipId = null,
    // ClipId resolved, on the /systems route. Null inside a facet, where the clip is listed
    // in the item's media instead.
    MediaRefDto? Clip = null);

public sealed record GameFacetDto(
    string Engine, IReadOnlyList<string> Platforms, string Status,
    string? EngineVersion = null, string? RenderPipeline = null,
    IReadOnlyList<string>? Inputs = null, string? Genre = null,
    string? PlayableUrl = null, IReadOnlyList<StorePageDto>? Stores = null,
    int? TeamSize = null, string? MyRole = null,
    string? JamName = null, string? JamPlacement = null,
    int? BuildSizeMb = null, string? Playtime = null,
    IReadOnlyList<SystemNoteDto>? Systems = null,
    IReadOnlyList<string>? SystemNames = null,
    // The trailer, a video in the library. The game page opens on it, above the facts.
    Guid? TrailerId = null);

public sealed record AspectDto(int Width, int Height);

/// <summary>One person or company on a film, and what they did.</summary>
public sealed record CreditDto(string Role, string Name, string? Attribution = null, string? Url = null);

/// <summary>
/// <paramref name="Credits"/> was the field the domain had and the API did not. <c>FilmFacet</c>
/// has carried a full credit list since it was written - nine roles, a licence attribution line,
/// a limit of thirty and a rule that the same person cannot hold the same role twice - and it
/// persisted correctly and was dropped at this boundary. So a filmmaker could not say who wrote
/// the music, which on a film is not a detail: it is often a contractual obligation.
/// </summary>
public sealed record FilmFacetDto(
    string Format, string Role,
    Guid? VideoId = null, Guid? PosterId = null, int? DurationSeconds = null,
    string? Client = null, IReadOnlyList<Guid>? ToolIds = null, AspectDto? Aspect = null,
    string? SpokenLanguage = null, IReadOnlyList<string>? Subtitles = null,
    string? ExternalUrl = null, IReadOnlyList<CreditDto>? Credits = null);

public sealed record PanelDto(
    int Order, Guid ImageId, string ShotNumber,
    string? Slugline = null, string? Action = null, string? Dialogue = null,
    string? CameraNote = null, int? LensMm = null, int? DurationMs = null,
    string? Out = null, Guid? DeliveredShotId = null,
    // ImageId and DeliveredShotId resolved, on the /panels route - the board is paged, so
    // its media rides with each page rather than with the item.
    MediaRefDto? Image = null, MediaRefDto? DeliveredShot = null);

/// <summary>
/// A board. <c>PanelCount</c> is what the public case study carries instead of the panels: it is
/// what a reader needs to decide whether to open the board, and it stays correct when
/// <c>Panels</c> arrives empty from a summarised read (ARCHITECTURE 03, BUILD-PLAN U8).
/// </summary>
public sealed record SequenceFacetDto(
    IReadOnlyList<PanelDto> Panels, AspectDto Aspect,
    int? FrameRate = null, string? BoardNote = null, int? PanelCount = null);

public sealed record GalleryItemDto(int Order, Guid MediaId, string? Caption = null);

public sealed record GalleryFacetDto(
    IReadOnlyList<GalleryItemDto> Items, string? Layout = null);

public sealed record DesignFacetDto(
    Guid DisciplineId, string? Client = null,
    IReadOnlyList<Guid>? ToolIds = null, IReadOnlyList<string>? Deliverables = null);

public sealed record GenerationStepDto(
    int Order, string Kind, string Model,
    string? ModelVersion = null, string? Prompt = null, string? NegativePrompt = null,
    long? Seed = null, IReadOnlyList<Guid>? ReferenceIds = null, Guid? OutputId = null,
    int? Iterations = null, bool IsPublic = true, string? Notes = null);

public sealed record ProvenanceFacetDto(
    IReadOnlyList<GenerationStepDto> Steps, string? Summary = null);

public sealed record BoardItemDto(int Order, Guid MediaId, string? Caption = null);

/// <summary>
/// A board: a titled folder of pictures kept with a piece. <c>Id</c> is the owner's handle on it
/// across saves (a new board sends an empty id and gets one back); <c>IsPublic</c> false keeps it
/// beside the piece and off the page - the public read never carries such a board, nor an empty one.
/// </summary>
public sealed record BoardDto(
    Guid Id, string Title, int Order, IReadOnlyList<BoardItemDto> Items, bool IsPublic = true);

public sealed record BoardsFacetDto(IReadOnlyList<BoardDto> Boards);
