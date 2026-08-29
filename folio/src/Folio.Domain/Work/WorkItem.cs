using Folio.Domain.Common;
using Folio.Domain.Composition;

namespace Folio.Domain.Work;

public abstract class WorkItem : AggregateRoot<WorkItemId>
{
#pragma warning disable CS8618 // EF Core materialization
    protected WorkItem() { }
#pragma warning restore CS8618

    public const int MaxTitleLength = 120;
    public const int MaxSummaryLength = 500;

    private readonly List<ContentBlock> _blocks = new();
    private readonly List<TagId> _tags = new();

    protected WorkItem(
        WorkItemId id, PortfolioId portfolioId, WorkKind kind,
        string title, string summary, Slug slug, DateRange period) : base(id)
    {
        PortfolioId = portfolioId;
        Kind = kind;
        Title = title;
        Summary = summary;
        Slug = slug;
        Period = period;
        State = PublicationState.Draft;
        Seo = SeoMetadata.Empty;
    }

    public PortfolioId PortfolioId { get; private set; }
    public WorkKind Kind { get; private set; }
    public string Title { get; private set; }
    public string Summary { get; private set; }
    public Slug Slug { get; private set; }
    public DateRange Period { get; private set; }
    public MediaId? CoverImage { get; private set; }
    public PublicationState State { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public SeoMetadata Seo { get; private set; }
    public LayoutSpec? CustomLayout { get; private set; }

    public IReadOnlyList<ContentBlock> Blocks => _blocks;
    public IReadOnlyList<TagId> Tags => _tags;

    protected static Result ValidateBasics(string title, string summary)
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

        State = PublicationState.Published;
        PublishedAt = clock.UtcNow;
        Raise(new WorkItemPublished(Id, PortfolioId, Slug.Value, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// Returns a published item to draft. Distinct from Archive: archiving records that the
    /// work is over, unpublishing records that it was not ready. Both leave the content intact.
    /// </summary>
    public Result Unpublish()
    {
        if (State != PublicationState.Published)
            return Result.Fail(new Error("work.not_published", "Only published items can be unpublished."));

        State = PublicationState.Draft;
        PublishedAt = null;
        return Result.Ok();
    }

    public Result Archive()
    {
        if (State != PublicationState.Published)
            return Result.Fail(new Error("work.not_published", "Only published items can be archived."));
        State = PublicationState.Archived;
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
}
