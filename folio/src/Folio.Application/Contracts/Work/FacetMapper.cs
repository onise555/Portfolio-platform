using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Contracts;

/// <summary>
/// Translates a facet between the wire and the domain.
///
/// <para>Inbound never constructs a facet directly: every branch goes through the domain factory,
/// so a request that violates an invariant comes back as the invariant's own error code rather
/// than as a half-built object that fails later somewhere less legible.</para>
/// </summary>
public static class FacetMapper
{
    public static Result<WorkFacet> ToDomain(FacetDto dto) =>
        (dto.Type ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "code" => Code(dto.Code),
            "game" => Game(dto.Game),
            "film" => Film(dto.Film),
            "sequence" => Sequence(dto.Sequence),
            "gallery" => Gallery(dto.Gallery),
            "design" => Design(dto.Design),
            "provenance" => Provenance(dto.Provenance),
            "boards" => Boards(dto.Boards),
            _ => Fail("facet.unknown_type", $"Unknown facet type '{dto.Type}'.")
        };

    /// <summary>
    /// <paramref name="summarise"/> is BUILD-PLAN U8. The public case study carries a board's size
    /// and a game's system names rather than their contents, because ARCHITECTURE 03 measured what
    /// the contents cost: sixty panels, each with a slugline, an action line, dialogue, a camera
    /// note, a lens, a duration and two media ids, roughly double the page - for a view most
    /// readers never open. The depth routes carry the rest.
    ///
    /// <para>Off by default, and off for the owner and for a preview: the editor and the person
    /// holding a share link are looking at the work itself, not skimming a page.</para>
    /// </summary>
    public static FacetDto FromDomain(WorkFacet facet, bool asOwner = false, bool summarise = false) => facet switch
    {
        CodeFacet c => new FacetDto("Code", Code: new CodeFacetDto(
            c.TechStack.Select(t => t.Value).ToList(),
            c.Repository?.Value, c.Live?.Value, c.Package?.Value,
            c.MyRole, c.TeamSize,
            c.Stats is null
                ? null
                : new RepoStatsDto(c.Stats.Stars, c.Stats.Forks, c.Stats.PrimaryLanguage,
                    c.Stats.LastCommit, c.Stats.TestCount, c.Stats.GuardrailCount))),

        GameFacet g => new FacetDto("Game", Game: new GameFacetDto(
            g.Engine, g.Platforms.Select(p => p.ToString()).ToList(), g.Status.ToString(),
            g.EngineVersion, g.RenderPipeline,
            g.Inputs.Select(i => i.ToString()).ToList(), g.Genre,
            g.PlayableUrl?.Value,
            g.Stores.Select(s => new StorePageDto(s.Store.ToString(), s.Url.Value)).ToList(),
            g.TeamSize, g.MyRole, g.JamName, g.JamPlacement, g.BuildSizeMb, g.Playtime,
            summarise
                ? new List<SystemNoteDto>()
                : g.Systems.Select(n => new SystemNoteDto(
                    n.Order, n.Name, n.Problem, n.Approach,
                    n.Language, n.Snippet, n.Source?.Value, n.Clip?.Value)).ToList(),
            g.Systems.OrderBy(n => n.Order).Select(n => n.Name).ToList(),
            g.Trailer?.Value)),

        FilmFacet f => new FacetDto("Film", Film: new FilmFacetDto(
            f.Format.ToString(), f.Role.ToString(),
            f.Video?.Value, f.Poster?.Value, (int?)f.Duration?.TotalSeconds,
            f.Client?.Name, f.Tools.Select(t => t.Value).ToList(),
            f.Aspect is { } a ? new AspectDto(a.Width, a.Height) : null,
            f.SpokenLanguage, f.Subtitles.ToList(), f.ExternalUrl?.Value,
            f.Credits.Select(c => new CreditDto(
                c.Role.ToString(), c.Name, c.Attribution, c.Url?.Value)).ToList())),

        SequenceFacet q => new FacetDto("Sequence", Sequence: new SequenceFacetDto(
            summarise
                ? new List<PanelDto>()
                : q.Panels.Select(p => new PanelDto(
                    p.Order, p.Image.Value, p.ShotNumber,
                    p.Slugline, p.Action, p.Dialogue, p.CameraNote,
                    p.LensMm, p.DurationMs, p.Out?.ToString(), p.DeliveredShot?.Value)).ToList(),
            new AspectDto(q.Aspect.Width, q.Aspect.Height), q.FrameRate, q.BoardNote,
            q.Panels.Count)),

        GalleryFacet l => new FacetDto("Gallery", Gallery: new GalleryFacetDto(
            l.Items.Select(i => new GalleryItemDto(i.Order, i.Media.Value, i.Caption)).ToList(),
            l.Layout?.ToString())),

        DesignFacet d => new FacetDto("Design", Design: new DesignFacetDto(
            d.Discipline.Value, d.Client?.Name,
            d.Tools.Select(t => t.Value).ToList(), d.Deliverables.ToList())),

        ProvenanceFacet v => new FacetDto("Provenance", Provenance: new ProvenanceFacetDto(
            v.Steps.Select(s => Step(s, asOwner)).ToList(),
            v.Summary)),

        // A visitor sees the boards the owner made public and filled; the owner sees them all.
        BoardsFacet b => new FacetDto("Boards", Boards: new BoardsFacetDto(
            b.Boards
                .Where(x => asOwner || (x.IsPublic && x.Items.Count > 0))
                .Select(x => new BoardDto(
                    x.Id, x.Title, x.Order,
                    x.Items.Select(i => new BoardItemDto(i.Order, i.Media.Value, i.Caption)).ToList(),
                    x.IsPublic))
                .ToList())),

        _ => throw new InvalidOperationException($"Unknown facet {facet.GetType().Name}.")
    };

    /// <summary>
    /// One generation step, as a particular reader is allowed to see it.
    ///
    /// <para><see cref="GenerationStep.IsPublic"/> existed, was stored, was round-tripped through
    /// JSON and was carried in the DTO, and hid nothing: the public case study shipped the prompt,
    /// the negative prompt and the seed of every step to anybody who asked. The facet's own
    /// documentation promises the opposite in two places, and says the hiding belongs exactly
    /// here - "the projection that builds a public view decides what a particular reader is
    /// shown".</para>
    ///
    /// <para><paramref name="asOwner"/> defaults to false so the safe answer is the one a caller
    /// gets by forgetting. A new read path that omits the flag under-discloses, which is
    /// recoverable; the other default leaks, which is not.</para>
    ///
    /// <para><see cref="GenerationStep.Iterations"/> survives either way, which is the point of
    /// the feature: the reader sees "three attempts, prompt withheld" rather than a blank, so the
    /// truth about the process stays on the page without anyone being made to give away how they
    /// work. <see cref="GenerationStep.Notes"/> is withheld too, which is one more field than the
    /// architecture's sentence lists: a note attached to a step whose prompt is being withheld is
    /// a note about that prompt, and the author who wanted it public can put it in the facet's
    /// <c>Summary</c>, where nothing is hidden.</para>
    /// </summary>
    private static GenerationStepDto Step(GenerationStep s, bool asOwner)
    {
        var withheld = !asOwner && !s.IsPublic;

        return new GenerationStepDto(
            s.Order, s.Kind.ToString(), s.Model, s.ModelVersion,
            withheld ? null : s.Prompt,
            withheld ? null : s.NegativePrompt,
            withheld ? null : s.Seed,
            s.References.Select(r => r.Value).ToList(), s.Output?.Value,
            s.Iterations, s.IsPublic,
            withheld ? null : s.Notes);
    }

    private static Result<WorkFacet> Code(CodeFacetDto? dto)
    {
        if (dto is null) return Missing("code");

        var repository = Mapping.Optional(dto.RepositoryUrl, WebUrl.Create);
        if (repository.IsFailure) return Result<WorkFacet>.Fail(repository.Error);
        var live = Mapping.Optional(dto.LiveUrl, WebUrl.Create);
        if (live.IsFailure) return Result<WorkFacet>.Fail(live.Error);
        var package = Mapping.Optional(dto.PackageUrl, WebUrl.Create);
        if (package.IsFailure) return Result<WorkFacet>.Fail(package.Error);

        return Widen(CodeFacet.Create(
            dto.TechnologyIds.Select(g => new TechnologyId(g)).ToList(),
            repository.Value, live.Value, package.Value,
            dto.MyRole, dto.TeamSize,
            dto.Stats is null
                ? null
                : new RepoStats(dto.Stats.Stars, dto.Stats.Forks, dto.Stats.PrimaryLanguage,
                    dto.Stats.LastCommit, dto.Stats.TestCount, dto.Stats.GuardrailCount)));
    }

    private static Result<WorkFacet> Game(GameFacetDto? dto)
    {
        if (dto is null) return Missing("game");

        var platforms = Enums<Platform>(dto.Platforms, "facet.platform");
        if (platforms.IsFailure) return Result<WorkFacet>.Fail(platforms.Error);

        var inputs = Enums<InputMethod>(dto.Inputs, "facet.input");
        if (inputs.IsFailure) return Result<WorkFacet>.Fail(inputs.Error);

        var status = Mapping.ToEnum<ReleaseStatus>(dto.Status, "facet.status");
        if (status.IsFailure) return Result<WorkFacet>.Fail(status.Error);

        var playable = Mapping.Optional(dto.PlayableUrl, WebUrl.Create);
        if (playable.IsFailure) return Result<WorkFacet>.Fail(playable.Error);

        var stores = new List<StorePage>();
        foreach (var store in dto.Stores ?? Array.Empty<StorePageDto>())
        {
            var front = Mapping.ToEnum<Storefront>(store.Store, "facet.storefront");
            if (front.IsFailure) return Result<WorkFacet>.Fail(front.Error);
            var url = WebUrl.Create(store.Url);
            if (url.IsFailure) return Result<WorkFacet>.Fail(url.Error);
            stores.Add(new StorePage(front.Value, url.Value));
        }

        var systems = new List<SystemNote>();
        foreach (var note in dto.Systems ?? Array.Empty<SystemNoteDto>())
        {
            var source = Mapping.Optional(note.SourceUrl, WebUrl.Create);
            if (source.IsFailure) return Result<WorkFacet>.Fail(source.Error);

            var built = SystemNote.Create(note.Order, note.Name, note.Problem, note.Approach,
                note.Language, note.Snippet, source.Value,
                note.ClipId is null ? null : new MediaId(note.ClipId.Value));
            if (built.IsFailure) return Result<WorkFacet>.Fail(built.Error);
            systems.Add(built.Value);
        }

        return Widen(GameFacet.Create(
            dto.Engine, platforms.Value, status.Value,
            dto.EngineVersion, dto.RenderPipeline, inputs.Value, dto.Genre,
            playable.Value, stores, dto.TeamSize, dto.MyRole,
            dto.JamName, dto.JamPlacement, dto.BuildSizeMb, dto.Playtime, systems,
            dto.TrailerId is null ? null : new MediaId(dto.TrailerId.Value)));
    }

    private static Result<WorkFacet> Film(FilmFacetDto? dto)
    {
        if (dto is null) return Missing("film");

        var format = Mapping.ToEnum<FilmFormat>(dto.Format, "facet.format");
        if (format.IsFailure) return Result<WorkFacet>.Fail(format.Error);

        var role = Mapping.ToEnum<ProductionRole>(dto.Role, "facet.role");
        if (role.IsFailure) return Result<WorkFacet>.Fail(role.Error);

        var external = Mapping.Optional(dto.ExternalUrl, WebUrl.Create);
        if (external.IsFailure) return Result<WorkFacet>.Fail(external.Error);

        var aspect = Aspect(dto.Aspect);
        if (aspect.IsFailure) return Result<WorkFacet>.Fail(aspect.Error);

        var credits = Credits(dto.Credits);
        if (credits.IsFailure) return Result<WorkFacet>.Fail(credits.Error);

        return Widen(FilmFacet.Create(
            format.Value, role.Value,
            dto.VideoId is null ? null : new MediaId(dto.VideoId.Value),
            dto.PosterId is null ? null : new MediaId(dto.PosterId.Value),
            dto.DurationSeconds is null ? null : TimeSpan.FromSeconds(dto.DurationSeconds.Value),
            string.IsNullOrWhiteSpace(dto.Client) ? null : new ClientRef(dto.Client),
            (dto.ToolIds ?? Array.Empty<Guid>()).Select(g => new ToolId(g)).ToList(),
            aspect.Value, dto.SpokenLanguage, dto.Subtitles, external.Value, credits.Value));
    }

    /// <summary>
    /// Credits, parsed one at a time so a bad role or a bad url names itself rather than failing
    /// the whole facet with a shrug.
    /// </summary>
    private static Result<IReadOnlyList<Credit>> Credits(IReadOnlyList<CreditDto>? dtos)
    {
        if (dtos is null || dtos.Count == 0)
            return Result<IReadOnlyList<Credit>>.Ok(Array.Empty<Credit>());

        var credits = new List<Credit>(dtos.Count);

        foreach (var dto in dtos)
        {
            var role = Mapping.ToEnum<CreditRole>(dto.Role, "credit.role");
            if (role.IsFailure) return Result<IReadOnlyList<Credit>>.Fail(role.Error);

            var url = Mapping.Optional(dto.Url, WebUrl.Create);
            if (url.IsFailure) return Result<IReadOnlyList<Credit>>.Fail(url.Error);

            var credit = Credit.Create(role.Value, dto.Name, dto.Attribution, url.Value);
            if (credit.IsFailure) return Result<IReadOnlyList<Credit>>.Fail(credit.Error);

            credits.Add(credit.Value);
        }

        return Result<IReadOnlyList<Credit>>.Ok(credits);
    }

    private static Result<WorkFacet> Sequence(SequenceFacetDto? dto)
    {
        if (dto is null) return Missing("sequence");

        var aspect = Aspect(dto.Aspect);
        if (aspect.IsFailure) return Result<WorkFacet>.Fail(aspect.Error);
        if (aspect.Value is null)
            return Fail("facet.aspect_required", "A storyboard needs one aspect ratio for the whole board.");

        var panels = new List<Panel>();
        foreach (var panel in dto.Panels)
        {
            var transition = Mapping.ToOptionalEnum<Transition>(panel.Out, "facet.transition");
            if (transition.IsFailure) return Result<WorkFacet>.Fail(transition.Error);

            var built = Panel.Create(panel.Order, new MediaId(panel.ImageId), panel.ShotNumber,
                panel.Slugline, panel.Action, panel.Dialogue, panel.CameraNote,
                panel.LensMm, panel.DurationMs, transition.Value,
                panel.DeliveredShotId is null ? null : new MediaId(panel.DeliveredShotId.Value));
            if (built.IsFailure) return Result<WorkFacet>.Fail(built.Error);
            panels.Add(built.Value);
        }

        return Widen(SequenceFacet.Create(panels, aspect.Value.Value, dto.FrameRate, dto.BoardNote));
    }

    private static Result<WorkFacet> Gallery(GalleryFacetDto? dto)
    {
        if (dto is null) return Missing("gallery");

        var layout = Mapping.ToOptionalEnum<LayoutPrimitive>(dto.Layout, "facet.gallery_layout");
        if (layout.IsFailure) return Result<WorkFacet>.Fail(layout.Error);

        var items = new List<GalleryItem>();
        foreach (var item in dto.Items)
        {
            var built = GalleryItem.Create(item.Order, new MediaId(item.MediaId), item.Caption);
            if (built.IsFailure) return Result<WorkFacet>.Fail(built.Error);
            items.Add(built.Value);
        }

        return Widen(GalleryFacet.Create(items, layout.Value));
    }

    private static Result<WorkFacet> Boards(BoardsFacetDto? dto)
    {
        if (dto is null) return Missing("boards");

        var boards = new List<Board>();
        foreach (var board in dto.Boards)
        {
            var items = new List<BoardItem>();
            foreach (var item in board.Items)
            {
                var builtItem = BoardItem.Create(item.Order, new MediaId(item.MediaId), item.Caption);
                if (builtItem.IsFailure) return Result<WorkFacet>.Fail(builtItem.Error);
                items.Add(builtItem.Value);
            }

            var built = Board.Create(board.Id, board.Title, board.Order, items, board.IsPublic);
            if (built.IsFailure) return Result<WorkFacet>.Fail(built.Error);
            boards.Add(built.Value);
        }

        return Widen(BoardsFacet.Create(boards));
    }

    private static Result<WorkFacet> Design(DesignFacetDto? dto)
    {
        if (dto is null) return Missing("design");

        return Widen(DesignFacet.Create(
            new DisciplineId(dto.DisciplineId),
            string.IsNullOrWhiteSpace(dto.Client) ? null : new ClientRef(dto.Client),
            (dto.ToolIds ?? Array.Empty<Guid>()).Select(g => new ToolId(g)).ToList(),
            dto.Deliverables));
    }

    private static Result<WorkFacet> Provenance(ProvenanceFacetDto? dto)
    {
        if (dto is null) return Missing("provenance");

        var steps = new List<GenerationStep>();
        foreach (var step in dto.Steps)
        {
            var kind = Mapping.ToEnum<StepKind>(step.Kind, "facet.step_kind");
            if (kind.IsFailure) return Result<WorkFacet>.Fail(kind.Error);

            var built = GenerationStep.Create(step.Order, kind.Value, step.Model, step.ModelVersion,
                step.Prompt, step.NegativePrompt, step.Seed,
                (step.ReferenceIds ?? Array.Empty<Guid>()).Select(g => new MediaId(g)).ToList(),
                step.OutputId is null ? null : new MediaId(step.OutputId.Value),
                step.Iterations, step.IsPublic, step.Notes);
            if (built.IsFailure) return Result<WorkFacet>.Fail(built.Error);
            steps.Add(built.Value);
        }

        return Widen(ProvenanceFacet.Create(steps, dto.Summary));
    }

    private static Result<AspectRatio?> Aspect(AspectDto? dto)
    {
        if (dto is null) return Result<AspectRatio?>.Ok(null);

        var built = AspectRatio.Create(dto.Width, dto.Height);
        return built.IsFailure
            ? Result<AspectRatio?>.Fail(built.Error)
            : Result<AspectRatio?>.Ok(built.Value);
    }

    private static Result<List<TEnum>> Enums<TEnum>(IReadOnlyList<string>? values, string errorCode)
        where TEnum : struct, Enum
    {
        var parsed = new List<TEnum>();

        foreach (var value in values ?? Array.Empty<string>())
        {
            var one = Mapping.ToEnum<TEnum>(value, errorCode);
            if (one.IsFailure) return Result<List<TEnum>>.Fail(one.Error);
            parsed.Add(one.Value);
        }

        return Result<List<TEnum>>.Ok(parsed);
    }

    private static Result<WorkFacet> Widen<TFacet>(Result<TFacet> result) where TFacet : WorkFacet =>
        result.IsFailure ? Result<WorkFacet>.Fail(result.Error) : Result<WorkFacet>.Ok(result.Value);

    private static Result<WorkFacet> Missing(string type) =>
        Fail("facet.payload_missing", $"A facet of type '{type}' carries no {type} payload.");

    private static Result<WorkFacet> Fail(string code, string message) =>
        Result<WorkFacet>.Fail(new Error(code, message));
}
