using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Portfolios;
using Folio.Domain.Work.Facets;

namespace Folio.Domain.Work;

/// <summary>
/// One piece of work.
///
/// <para>Concrete and sealed, where it used to be an abstract base over SoftwareProject,
/// MediaProduction and DesignWork. That hierarchy asked which single thing a piece of work was,
/// and answered wrongly for most of this portfolio: a Unity project is source code and a playable
/// build, an AI short film is a film, a shot sequence and a record of how it was made. What an
/// item contains is now carried by its facets, and whose work it is by its disciplines - two
/// questions the old <c>Kind</c> column answered as one.</para>
/// </summary>
public sealed class WorkItem : AggregateRoot<WorkItemId>
{
#pragma warning disable CS8618 // EF Core materialization
    private WorkItem() { }
#pragma warning restore CS8618

    public const int MaxTitleLength = 120;
    public const int MaxSummaryLength = 500;
    public const int MaxAwards = 12;

    private readonly List<ContentBlock> _blocks = new();
    private readonly List<TagId> _tags = new();
    private readonly List<WorkFacet> _facets = new();
    private readonly List<DisciplineId> _disciplines = new();
    private readonly List<BlockTranslation> _blockTranslations = new();
    private readonly List<AwardEntry> _awards = new();
    private readonly List<Translation> _translations = new();

    private WorkItem(
        WorkItemId id, PortfolioId portfolioId,
        string title, string summary, Slug slug, DateRange period, string primaryLanguage) : base(id)
    {
        PortfolioId = portfolioId;
        Title = title;
        Summary = summary;
        Slug = slug;
        Period = period;
        State = PublicationState.Draft;
        Seo = SeoMetadata.Empty;
        PrimaryLanguage = primaryLanguage;
    }

    public PortfolioId PortfolioId { get; private set; }
    public string Title { get; private set; }
    public string Summary { get; private set; }
    public Slug Slug { get; private set; }
    public DateRange Period { get; private set; }
    public MediaId? CoverImage { get; private set; }
    public PublicationState State { get; private set; }

    /// <summary>
    /// When this item was moved to the bin, or null while it is live.
    ///
    /// <para>Every delete in this system was irreversible, and a work item is the one thing worth
    /// making reversible: it is months of writing, it has a revision history that is useless once
    /// the item it belongs to is gone, and the button that destroys it sits next to the button
    /// that edits it. A mis-click cost everything and there was no undo, not even a slow one.</para>
    ///
    /// <para>Two acts rather than a flag on one: deleting a live item bins it, and deleting a
    /// binned item destroys it. That is how a bin behaves, it needs no new verb in the API, and it
    /// keeps the destructive step something a person has to ask for twice.</para>
    ///
    /// <para>A binned item is hidden by a global query filter, so every read - the public page,
    /// the list, the search, the sitemap - stops seeing it without any of them being changed. The
    /// places that must still see it say so with <c>IgnoreQueryFilters</c>, and each of those is
    /// a decision rather than an oversight.</para>
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>
    /// Moves the item to the bin. Its references are left exactly as they are: a binned item is
    /// restorable, and releasing the skill that cites it or the link that highlights it would make
    /// the restore give back a page with its context stripped off.
    /// </summary>
    public Result Bin(IDateTimeProvider clock)
    {
        if (DeletedAt is not null)
            return Result.Fail(new Error("work.already_deleted", "This work item is already in the bin."));

        DeletedAt = clock.UtcNow;
        return Result.Ok();
    }

    /// <summary>Takes it back out, in whatever publication state it was in when it went in.</summary>
    public Result Restore()
    {
        if (DeletedAt is null)
            return Result.Fail(new Error("work.not_deleted", "This work item is not in the bin."));

        DeletedAt = null;
        return Result.Ok();
    }

    /// <summary>
    /// The language <see cref="Title"/> and <see cref="Summary"/> are actually written in, copied
    /// from the portfolio's default when the item is created.
    ///
    /// <para>It used to be the constant "en", asserted in three places: the sitemap declared it
    /// as the hreflang of every page, <see cref="SetTranslation"/> refused a translation into it
    /// on the grounds that it was already the item's own text, and <see cref="InLanguage"/>
    /// returned it as the code of the fallback. For a Georgian case study all three were false,
    /// and the first was the damaging one - an hreflang naming the wrong language is worse for a
    /// crawler than no hreflang at all.</para>
    ///
    /// <para>Per item rather than read from the portfolio, so one English case study on an
    /// otherwise Georgian site is an ordinary thing to have rather than a contradiction, and so
    /// nothing here needs to load another aggregate to know what language it is in.</para>
    /// </summary>
    public string PrimaryLanguage { get; private set; } = Translation.Default;
    public DateTimeOffset? PublishedAt { get; private set; }
    public SeoMetadata Seo { get; private set; }
    public LayoutSpec? CustomLayout { get; private set; }

    public IReadOnlyList<ContentBlock> Blocks => _blocks;
    public IReadOnlyList<TagId> Tags => _tags;
    public IReadOnlyList<WorkFacet> Facets => _facets;

    /// <summary>
    /// The fields of practice this work is filed under.
    ///
    /// <para>Deliberately not derived from the facets. A game carries a code facet and is still
    /// games work, not fullstack work; a facet says what kind of content an item has, while a
    /// discipline says whose work it is. Conflating the two is what would surface Unity projects
    /// in a backend listing, which is the one thing a portfolio serving three practices cannot
    /// afford to get wrong.</para>
    /// </summary>
    public IReadOnlyList<DisciplineId> Disciplines => _disciplines;

    /// <summary>
    /// What this piece of work won. On the item rather than on the portfolio, because a jam
    /// placement, a festival selection or a hackathon result belongs to the thing that won it -
    /// a certificate is a fact about the person, and these are facts about the work. It reads
    /// differently on a card too: "Best Game, Ludum Dare 57" under the game, not in a list of
    /// achievements detached from what earned them.
    /// </summary>
    public IReadOnlyList<AwardEntry> Awards => _awards;

    public Result ReplaceAwards(IReadOnlyList<AwardEntry> awards)
    {
        if (awards.Count > MaxAwards)
            return Result.Fail(new Error("work.awards_limit", $"At most {MaxAwards} awards."));

        // Newest first, because that is the only order anyone reads a list of prizes in and
        // storing submission order would let an old one sit on top and date the whole entry.
        var ordered = awards.OrderByDescending(a => a.ReceivedOn).ToList();
        _awards.Clear();
        _awards.AddRange(ordered);
        return Result.Ok();
    }

    /// <summary>
    /// Other-language versions of this item's title and summary. Empty is the normal case:
    /// SPEC 19 makes the second version optional and per item, so a page without one falls back
    /// to <see cref="PrimaryLanguage"/> - the language it was written in - rather than a gap.
    /// </summary>
    public IReadOnlyList<Translation> Translations => _translations;

    /// <summary>
    /// Adds or replaces one language. Upsert rather than add, because "translate this again,
    /// better" is the common edit and an append-only list would quietly keep the worse one.
    /// </summary>
    public Result SetTranslation(Translation translation)
    {
        // The primary language is the item's own Title and Summary. A translation into it would
        // be a second title in the same language that nothing knows how to choose between.
        if (string.Equals(translation.Language, PrimaryLanguage, StringComparison.Ordinal))
            return Result.Fail(new Error("translation.primary",
                $"{PrimaryLanguage} is this item's own language and is written on the item itself."));

        _translations.RemoveAll(t => string.Equals(t.Language, translation.Language, StringComparison.Ordinal));
        _translations.Add(translation);
        return Result.Ok();
    }

    /// <summary>
    /// Removes a language: its title and summary, and its blocks with them - a piece is read in
    /// one language at a time, and blocks left behind in a language with no title would be a
    /// translation nothing could ever serve.
    /// </summary>
    public Result RemoveTranslation(string language)
    {
        var code = (language ?? string.Empty).Trim().ToLowerInvariant();
        var removed = _translations.RemoveAll(t => string.Equals(t.Language, code, StringComparison.Ordinal))
                      + _blockTranslations.RemoveAll(t => string.Equals(t.Language, code, StringComparison.Ordinal));

        return removed == 0
            ? Result.Fail(new Error("translation.not_found", "There is no translation in that language."))
            : Result.Ok();
    }

    /// <summary>The case study's blocks in other languages; the piece's own are <see cref="Blocks"/>.</summary>
    public IReadOnlyList<BlockTranslation> BlockTranslations => _blockTranslations;

    /// <summary>
    /// Adds or replaces the blocks in one language. The title and summary have to be translated
    /// first: a reader is given the piece in one language, chosen by its title, so blocks in a
    /// language with no title could never be served - and a Georgian case study under an English
    /// title is exactly the half-translated page the pairing in <see cref="InLanguage"/> exists
    /// to prevent.
    /// </summary>
    public Result SetBlockTranslation(BlockTranslation translation)
    {
        if (string.Equals(translation.Language, PrimaryLanguage, StringComparison.Ordinal))
            return Result.Fail(new Error("translation.primary",
                $"{PrimaryLanguage} is this item's own language and is written on the item itself."));

        if (!_translations.Any(t => string.Equals(t.Language, translation.Language, StringComparison.Ordinal)))
            return Result.Fail(new Error("translation.text_required",
                "Translate the title and summary into this language first; the blocks follow the language the title is read in."));

        _blockTranslations.RemoveAll(t => string.Equals(t.Language, translation.Language, StringComparison.Ordinal));
        _blockTranslations.Add(translation);
        return Result.Ok();
    }

    /// <summary>Removes only the blocks of a language, leaving its title and summary.</summary>
    public Result RemoveBlockTranslation(string language)
    {
        var code = Translation.Normalise(language);
        return _blockTranslations.RemoveAll(t => string.Equals(t.Language, code, StringComparison.Ordinal)) == 0
            ? Result.Fail(new Error("translation.not_found", "There is no translation in that language."))
            : Result.Ok();
    }

    /// <summary>
    /// The blocks for a reader of <paramref name="language"/>: the translated ones when this
    /// language has them, the piece's own otherwise. Asked with the language the title was
    /// resolved to, so the blocks never disagree with the title above them.
    /// </summary>
    public IReadOnlyList<ContentBlock> BlocksIn(string? language)
    {
        var code = Translation.Normalise(language);
        return _blockTranslations.FirstOrDefault(t => string.Equals(t.Language, code, StringComparison.Ordinal))?.Blocks
               ?? Blocks;
    }

    /// <summary>
    /// The title and summary a reader asking for <paramref name="language"/> should see, falling
    /// back to the primary. Returned as a pair rather than resolved field by field, so a half
    /// translated item never shows a Georgian title above an English summary.
    /// </summary>
    public (string Title, string Summary, string Language) InLanguage(string? language)
    {
        var code = (language ?? string.Empty).Trim().ToLowerInvariant();

        var match = _translations.FirstOrDefault(
            t => string.Equals(t.Language, code, StringComparison.Ordinal));

        return match is null
            ? (Title, Summary, PrimaryLanguage)
            : (match.Title, match.Summary, match.Language);
    }

    public Result ReplaceDisciplines(IReadOnlyList<DisciplineId> disciplines)
    {
        if (disciplines.Count == 0)
            return Result.Fail(new Error("work.disciplines_required",
                "Work has to be filed under at least one discipline."));
        if (disciplines.Distinct().Count() != disciplines.Count)
            return Result.Fail(new Error("work.disciplines_duplicate", "Disciplines must be unique."));

        var copy = disciplines.ToList();
        _disciplines.Clear();
        _disciplines.AddRange(copy);
        return Result.Ok();
    }

    /// <summary>
    /// The facet of a given kind, or null. Typed so a caller reads
    /// <c>item.Facet&lt;GameFacet&gt;()</c> rather than casting the result of a search.
    ///
    /// <para>First, not Single: uniqueness is enforced on <see cref="FacetKind"/>, and the type
    /// parameter is allowed to be <see cref="WorkFacet"/> itself, which every facet matches.</para>
    /// </summary>
    public TFacet? Facet<TFacet>() where TFacet : WorkFacet =>
        _facets.OfType<TFacet>().FirstOrDefault();

    public bool Has(FacetKind kind) => _facets.Any(f => f.Kind == kind);

    public Result AddFacet(WorkFacet facet)
    {
        if (Has(facet.Kind))
            return Result.Fail(new Error("work.facet_duplicate",
                $"This item already has a {facet.Kind} facet."));

        _facets.Add(facet);
        return Result.Ok();
    }

    public Result RemoveFacet(FacetKind kind)
    {
        var existing = _facets.FirstOrDefault(f => f.Kind == kind);
        if (existing is null)
            return Result.Fail(new Error("work.facet_not_found",
                $"This item has no {kind} facet."));

        _facets.Remove(existing);
        return Result.Ok();
    }

    /// <summary>
    /// Replaces one facet in place, or adds it if absent. The editing surface updates a whole
    /// facet at a time, and remove-then-add would leave the item briefly without one.
    /// </summary>
    public Result SetFacet(WorkFacet facet)
    {
        _facets.RemoveAll(f => f.Kind == facet.Kind);
        _facets.Add(facet);
        return Result.Ok();
    }

    // A taxonomy merge, one id swapped for another wherever this piece holds it: in its own
    // lists and inside the facets that name it. Each answers whether anything changed, so the
    // merge counts what it touched. Facets are swapped where they stand rather than through
    // SetFacet, which would move the replaced facet to the end of the list.

    public bool RepointTechnology(TechnologyId from, TechnologyId into) =>
        Facet<CodeFacet>() is { } code && SwapFacet(code, code.WithTechnology(from, into));

    public bool RepointTool(ToolId from, ToolId into)
    {
        var film = Facet<FilmFacet>() is { } f && SwapFacet(f, f.WithTool(from, into));
        var design = Facet<DesignFacet>() is { } d && SwapFacet(d, d.WithTool(from, into));
        return film || design;
    }

    public bool RepointTag(TagId from, TagId into)
    {
        var tags = Repoint.Ids(_tags.ToList(), from, into);
        if (tags.Count == _tags.Count && tags.SequenceEqual(_tags)) return false;

        _tags.Clear();
        _tags.AddRange(tags);
        return true;
    }

    public bool RepointDiscipline(DisciplineId from, DisciplineId into)
    {
        var changed = false;
        var disciplines = Repoint.Ids(_disciplines.ToList(), from, into);
        if (!disciplines.SequenceEqual(_disciplines))
        {
            _disciplines.Clear();
            _disciplines.AddRange(disciplines);
            changed = true;
        }

        if (Facet<DesignFacet>() is { } design && SwapFacet(design, design.WithDiscipline(from, into)))
            changed = true;

        return changed;
    }

    private bool SwapFacet(WorkFacet current, WorkFacet next)
    {
        if (ReferenceEquals(current, next)) return false;
        _facets[_facets.IndexOf(current)] = next;
        return true;
    }

    public Result ReplaceFacets(IReadOnlyList<WorkFacet> facets)
    {
        if (facets.Select(f => f.Kind).Distinct().Count() != facets.Count)
            return Result.Fail(new Error("work.facet_duplicate",
                "An item may carry at most one facet of each kind."));

        var copy = facets.ToList();
        _facets.Clear();
        _facets.AddRange(copy);
        return Result.Ok();
    }

    /// <summary>
    /// Creates a work item with nothing on it but its identity, its period and the disciplines it
    /// is filed under. Facets, blocks, tags and a cover are added afterwards, because an item is
    /// written before it is finished and the alternative is a factory with forty parameters.
    /// </summary>
    /// <summary>
    /// <paramref name="primaryLanguage"/> is the portfolio's default locale. It is optional here
    /// and falls back to <see cref="Translation.Default"/> so a fixture that does not care can
    /// leave it out; the one caller that matters - creating an item under a real portfolio -
    /// passes the portfolio's own.
    /// </summary>
    public static Result<WorkItem> Create(
        PortfolioId portfolioId, string title, string summary, Slug slug, DateRange period,
        IReadOnlyList<DisciplineId> disciplines, string? primaryLanguage = null)
    {
        var basics = ValidateBasics(title, summary);
        if (basics.IsFailure) return Result<WorkItem>.Fail(basics.Error);

        var language = Translation.Normalise(primaryLanguage);
        if (!Translation.IsSupported(language)) language = Translation.Default;

        var item = new WorkItem(
            WorkItemId.New(), portfolioId, title.Trim(), summary.Trim(), slug, period, language);

        var filed = item.ReplaceDisciplines(disciplines);
        if (filed.IsFailure) return Result<WorkItem>.Fail(filed.Error);

        return Result<WorkItem>.Ok(item);
    }

    private static Result ValidateBasics(string title, string summary)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxTitleLength)
            return Result.Fail(new Error("work.title", $"Title is required (max {MaxTitleLength} chars)."));
        if (string.IsNullOrWhiteSpace(summary) || summary.Trim().Length > MaxSummaryLength)
            return Result.Fail(new Error("work.summary", $"Summary is required (max {MaxSummaryLength} chars)."));
        return Result.Ok();
    }

    public Result UpdateBasics(string title, string summary)
    {
        var check = ValidateBasics(title, summary);
        if (check.IsFailure) return check;
        Title = title.Trim();
        Summary = summary.Trim();
        return Result.Ok();
    }

    /// <summary>
    /// Says that this item is being deleted, so anything holding its id can let go.
    ///
    /// <para>On the aggregate rather than in the handler because the handler is not the only way
    /// an item can leave - a portfolio cascade removes them too - and an event raised by the
    /// thing it happened to cannot be forgotten by a second caller.</para>
    /// </summary>
    public void MarkDeleted(IDateTimeProvider clock) =>
        Raise(new WorkItemDeleted(Id, PortfolioId, clock.UtcNow, Seo.OgImage));

    public void SetCover(MediaId media) => CoverImage = media;

    public Result UpdatePeriod(DateRange period)
    {
        Period = period;
        return Result.Ok();
    }

    public Result UpdateSeo(SeoMetadata seo)
    {
        Seo = seo;
        return Result.Ok();
    }

    public Result SetCustomLayout(LayoutSpec? layout)
    {
        CustomLayout = layout;
        return Result.Ok();
    }

    public Result AddBlock(ContentBlock block)
    {
        if (block.Order != _blocks.Count)
            return Result.Fail(new Error("work.block_order",
                $"Next block must have order {_blocks.Count}, got {block.Order}."));
        _blocks.Add(block);
        return Result.Ok();
    }

    /// <summary>
    /// Removes one block and closes the gap. Orders stay contiguous from zero because the whole
    /// list is renumbered — records make that safe: `with` on the abstract base clones the real
    /// runtime type, so a code block stays a code block.
    /// </summary>
    public Result RemoveBlock(BlockId id)
    {
        var existing = _blocks.FirstOrDefault(b => b.Id == id);
        if (existing is null)
            return Result.Fail(new Error("work.block_not_found", "This block is not part of the item."));

        var remaining = _blocks
            .Where(b => b.Id != id)
            .OrderBy(b => b.Order)
            .Select((block, index) => block with { Order = index })
            .ToList();

        _blocks.Clear();
        _blocks.AddRange(remaining);
        return Result.Ok();
    }

    public Result ReplaceBlocks(IReadOnlyList<ContentBlock> blocks)
    {
        if (blocks.Select(b => b.Id).Distinct().Count() != blocks.Count)
            return Result.Fail(new Error("work.blocks_invalid", "Block ids must be unique."));

        var orders = blocks.Select(b => b.Order).OrderBy(o => o).ToList();
        for (var i = 0; i < orders.Count; i++)
        {
            if (orders[i] != i)
                return Result.Fail(new Error("work.blocks_invalid",
                    "Block orders must be contiguous starting at 0."));
        }

        var ordered = blocks.OrderBy(b => b.Order).ToList();
        _blocks.Clear();
        _blocks.AddRange(ordered);
        return Result.Ok();
    }

    public Result ReplaceTags(IReadOnlyList<TagId> tags)
    {
        if (tags.Distinct().Count() != tags.Count)
            return Result.Fail(new Error("work.tags_duplicate", "Tags must be unique."));
        var copy = tags.ToList();
        _tags.Clear();
        _tags.AddRange(copy);
        return Result.Ok();
    }

    public Result Publish(IDateTimeProvider clock)
    {
        if (State == PublicationState.Published)
            return Result.Fail(new Error("work.already_published", "Work item is already published."));
        if (CoverImage is null)
            return Result.Fail(new Error("work.cover_required", "A cover image is required to publish."));
        if (_blocks.Count == 0)
            return Result.Fail(new Error("work.blocks_required", "At least one content block is required to publish."));

        // Under the old hierarchy every item was a software project or a production or a design,
        // so it always carried something discipline-specific. A facetless item carries nothing:
        // no repository, no build, no board, nothing a visitor filtering by discipline could be
        // shown. It is a blog post in the work list.
        if (_facets.Count == 0)
            return Result.Fail(new Error("work.facet_required", "At least one facet is required to publish."));

        State = PublicationState.Published;
        PublishedAt = clock.UtcNow;
        // Cleared here rather than by the scheduler, so publishing by hand also disarms it: two
        // routes into one state, and only one of them would have remembered.
        ScheduledPublishAt = null;
        // A hand-over is answered by publishing.
        ReadyAt = null;
        ReadyBy = null;

        Raise(new WorkItemPublished(Id, PortfolioId, Slug.Value, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Returns a published item to draft. Distinct from Archive: archiving records that the
    /// work is over, unpublishing records that it was not ready. Both leave the content intact.
    /// </summary>
    /// <summary>
    /// When this is due to publish itself, if it is.
    ///
    /// <para>BUILD-PLAN L3. The case for it is the one a person actually has: work is finished on
    /// a Thursday evening and should appear on Monday morning, and the alternative is remembering
    /// to press a button at the right moment or publishing at the wrong one.</para>
    ///
    /// <para>It is a request, not a state. The item stays a draft until something publishes it,
    /// and that something goes through <see cref="Publish"/> like every other caller - so a
    /// scheduled item with no cover is refused at the moment it is due, exactly as it would be
    /// refused by hand, rather than reaching the public web incomplete.</para>
    /// </summary>
    public DateTimeOffset? ScheduledPublishAt { get; private set; }

    /// <summary>
    /// When someone said this draft is ready for the owner to publish, and who: a collaborator's
    /// hand-over (docs/ROLES.md), shown in the owner's "Needs you". A draft only; publishing it,
    /// or the owner sending it back, clears both.
    /// </summary>
    public DateTimeOffset? ReadyAt { get; private set; }

    /// <summary>Who marked it ready. See <see cref="ReadyAt"/>.</summary>
    public UserId? ReadyBy { get; private set; }

    /// <summary>"Ready for the owner": a draft's hand-over. Marking it again moves the moment.</summary>
    public Result MarkReady(UserId by, IDateTimeProvider clock)
    {
        if (State != PublicationState.Draft)
            return Result.Fail(new Error("work.ready_not_draft", "Only a draft can be handed over as ready."));
        ReadyAt = clock.UtcNow;
        ReadyBy = by;
        return Result.Ok();
    }

    /// <summary>Back to work: the owner sends it back, or whoever marked it takes the mark off.</summary>
    public Result ClearReady()
    {
        ReadyAt = null;
        ReadyBy = null;
        return Result.Ok();
    }

    /// <summary>
    /// Asks for this to publish itself at a given moment.
    ///
    /// <para>The time has to be in the future: scheduling something for the past is either a
    /// mistake or a way of saying "now", and "now" already has a button. Publishing clears it, so
    /// a schedule cannot fire twice, and unpublishing does not restore it - an item taken down on
    /// purpose must not put itself back up.</para>
    /// </summary>
    public Result SchedulePublish(DateTimeOffset at, IDateTimeProvider clock)
    {
        if (State == PublicationState.Published)
            return Result.Fail(new Error("work.already_published",
                "This is already published; scheduling it would do nothing."));

        if (State == PublicationState.Archived)
            return Result.Fail(new Error("work.archived",
                "An archived item cannot schedule itself to publish."));

        if (at <= clock.UtcNow)
            return Result.Fail(new Error("work.schedule_past",
                "A publication time must be in the future."));

        ScheduledPublishAt = at;
        return Result.Ok();
    }

    /// <summary>Calls it off. Silent when nothing was scheduled: the caller wanted it unscheduled.</summary>
    public Result CancelScheduledPublish()
    {
        ScheduledPublishAt = null;
        return Result.Ok();
    }

    /// <summary>Back to draft, and off every public surface. See <see cref="WorkItemUnpublished"/>.</summary>
    public Result Unpublish(IDateTimeProvider clock)
    {
        if (State != PublicationState.Published)
            return Result.Fail(new Error("work.not_published", "Only published items can be unpublished."));

        State = PublicationState.Draft;
        PublishedAt = null;

        Raise(new WorkItemUnpublished(Id, PortfolioId, Slug.Value, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Files the item away as finished. A different act from unpublishing, and it raises its own
    /// event rather than reusing that one: the consequence for a cache is identical, but a
    /// subscriber that wants to tell the two apart cannot un-merge them later.
    /// </summary>
    public Result Archive(IDateTimeProvider clock)
    {
        if (State != PublicationState.Published)
            return Result.Fail(new Error("work.not_published", "Only published items can be archived."));

        State = PublicationState.Archived;

        Raise(new WorkItemArchived(Id, PortfolioId, Slug.Value, clock.UtcNow));
        return Result.Ok();
    }

    public Result ChangeSlug(Slug newSlug, IDateTimeProvider clock)
    {
        if (newSlug.Value == Slug.Value) return Result.Ok();
        var old = Slug;
        Slug = newSlug;
        if (State == PublicationState.Published)
            Raise(new WorkItemSlugChanged(Id, old.Value, newSlug.Value, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Every media asset this item refers to, by id. The cover, the og:image, the media and
    /// comparison blocks, and inside the facets: a film's video and poster, a gallery's items, a
    /// sequence's panel images and delivered shots, a game's system clips, a provenance step's
    /// references and output.
    ///
    /// <para>Written here rather than in a projection because the aggregate is the one thing
    /// that knows where it keeps its pictures. Every public response carried these as bare ids,
    /// and the only route that resolved an id was the owner's - so a visitor could be sent a
    /// case study and draw its cover and nothing else. The public projections resolve this set
    /// once and ship it beside the ids.</para>
    /// </summary>
    public IReadOnlySet<MediaId> MediaReferences()
    {
        var ids = new HashSet<MediaId>();

        if (CoverImage is { } cover) ids.Add(cover);
        if (Seo.OgImage is { } og) ids.Add(og);

        foreach (var block in _blocks)
        {
            switch (block)
            {
                case MediaBlock m: ids.Add(m.Media); break;
                case ComparisonBlock c: ids.Add(c.Before); ids.Add(c.After); break;
            }
        }

        foreach (var facet in _facets)
        {
            switch (facet)
            {
                case FilmFacet f:
                    if (f.Video is { } v) ids.Add(v);
                    if (f.Poster is { } p) ids.Add(p);
                    break;
                case GalleryFacet g:
                    foreach (var item in g.Items) ids.Add(item.Media);
                    break;
                case BoardsFacet boards:
                    foreach (var board in boards.Boards)
                        foreach (var item in board.Items) ids.Add(item.Media);
                    break;
                case SequenceFacet s:
                    foreach (var panel in s.Panels)
                    {
                        ids.Add(panel.Image);
                        if (panel.DeliveredShot is { } shot) ids.Add(shot);
                    }
                    break;
                case GameFacet game:
                    if (game.Trailer is { } trailer) ids.Add(trailer);
                    foreach (var note in game.Systems)
                        if (note.Clip is { } clip) ids.Add(clip);
                    break;
                case ProvenanceFacet prov:
                    foreach (var step in prov.Steps)
                    {
                        foreach (var r in step.References) ids.Add(r);
                        if (step.Output is { } o) ids.Add(o);
                    }
                    break;
            }
        }

        return ids;
    }
}
