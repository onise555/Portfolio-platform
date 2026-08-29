using Folio.Domain.Common;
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
/// reads as <c>{"type":"game","game":{...}}</c>. Adding a facet is one record, one field here and
/// one arm in each direction of <see cref="FacetMap"/>. Film, Sequence, Gallery, Design and
/// Provenance arrive with their domain types; ADR-16 shows the finished shape.</para>
/// </summary>
public sealed record FacetSnap(
    string Type,
    CodeFacetSnap? Code = null,
    GameFacetSnap? Game = null);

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
    int? BuildSizeMb, string? Playtime, IReadOnlyList<SystemNoteSnap> Systems);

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
                n.Language, n.Snippet, n.Source?.Value, n.Clip?.Value)).ToList())),

        _ => throw new InvalidOperationException($"Unknown facet {facet.GetType().Name}.")
    };

    public static WorkFacet To(FacetSnap s) => s.Type switch
    {
        "code" => ToCode(s.Code ?? throw Missing("code")),
        "game" => ToGame(s.Game ?? throw Missing("game")),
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
                n.Clip is null ? null : new MediaId(n.Clip.Value)).Value).ToList()).Value;

    private static WebUrl? Url(string? raw) => raw is null ? null : WebUrl.Create(raw).Value;

    private static InvalidOperationException Missing(string type) =>
        new($"A facet stored as '{type}' carries no {type} payload.");
}
