using Folio.Domain.Common;

namespace Folio.Domain.Media;

/// <summary>
/// What a collection is for. A board belongs to one work item; the rest are the owner's filing.
/// </summary>
public enum MediaCollectionKind { Board, Gallery, References, Loose }

public sealed record MediaCollectionItem(MediaId Media, int Order);

/// <summary>
/// A named group of images.
///
/// <para>Media had one index - owner and kind - and nothing else: no name, no folder, no tag. A
/// forty-panel board across several films is hundreds of images in one flat list, which makes the
/// admin unusable long before it makes anything fail. This is the filing the owner does; it is
/// not what a page renders, which is what facets are for.</para>
///
/// <para>A board names the work item it belongs to, so the admin can offer "the panels for this
/// film" without the owner tagging each one. The other kinds have no owner beyond the person.</para>
/// </summary>
public sealed class MediaCollection : AggregateRoot<MediaCollectionId>
{
#pragma warning disable CS8618 // EF Core materialization
    private MediaCollection() { }
#pragma warning restore CS8618

    public const int MaxName = 80;
    public const int MaxItems = 400;

    private readonly List<MediaCollectionItem> _items = new();

    private MediaCollection(
        MediaCollectionId id, UserId ownerId, string name, MediaCollectionKind kind, WorkItemId? workItem)
        : base(id)
    {
        OwnerId = ownerId;
        Name = name;
        Kind = kind;
        WorkItem = workItem;
    }

    public UserId OwnerId { get; private set; }
    public string Name { get; private set; }
    public MediaCollectionKind Kind { get; private set; }

    /// <summary>Set only for a board, which belongs to the item it was drawn for.</summary>
    public WorkItemId? WorkItem { get; private set; }


    public IReadOnlyList<MediaCollectionItem> Items => _items;

    public static Result<MediaCollection> Create(
        UserId ownerId, string name, MediaCollectionKind kind, WorkItemId? workItem = null)
    {
        var check = Validate(name, kind, workItem);
        if (check.IsFailure) return Result<MediaCollection>.Fail(check.Error);

        return Result<MediaCollection>.Ok(
            new MediaCollection(MediaCollectionId.New(), ownerId, name.Trim(), kind, workItem));
    }

    public Result Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxName)
            return Result.Fail(new Error("collection.name", $"A name is required (max {MaxName} chars)."));

        Name = name.Trim();
        return Result.Ok();
    }

    public Result ReplaceItems(IReadOnlyList<MediaCollectionItem> items)
    {
        if (items.Count > MaxItems)
            return Result.Fail(new Error("collection.items_limit", $"At most {MaxItems} images."));
        if (items.Select(i => i.Media).Distinct().Count() != items.Count)
            return Result.Fail(new Error("collection.items_duplicate", "Each image appears once."));

        // Ordered and contiguous, because the order is the point: a board read out of sequence is
        // a pile of drawings.
        var ordered = items.OrderBy(i => i.Order).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Order != i)
                return Result.Fail(new Error("collection.items_order",
                    "Item orders must be contiguous starting at 0."));
        }

        _items.Clear();
        _items.AddRange(ordered);
        return Result.Ok();
    }

    private static Result Validate(string name, MediaCollectionKind kind, WorkItemId? workItem)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxName)
            return Result.Fail(new Error("collection.name", $"A name is required (max {MaxName} chars)."));

        // A board without its item cannot be offered where it is needed, and an item on any other
        // kind is a relationship the admin would show and nothing would honour.
        if (kind == MediaCollectionKind.Board && workItem is null)
            return Result.Fail(new Error("collection.board_work_item",
                "A board belongs to a work item; name which one."));
        if (kind != MediaCollectionKind.Board && workItem is not null)
            return Result.Fail(new Error("collection.work_item_unexpected",
                "Only a board belongs to a work item."));

        return Result.Ok();
    }
}
