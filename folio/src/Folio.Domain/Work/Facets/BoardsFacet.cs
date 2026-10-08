using Folio.Domain.Common;

namespace Folio.Domain.Work.Facets;

/// <summary>
/// One picture on a board: where it sits, which asset it is, and an optional line under it. The
/// same rules as a gallery item - a caption is editorial, not alt text, and most pictures never
/// need one.
/// </summary>
public sealed record BoardItem
{
    public const int MaxCaption = 200;

    private BoardItem(int order, MediaId media, string? caption)
    {
        Order = order;
        Media = media;
        Caption = caption;
    }

    public int Order { get; }
    public MediaId Media { get; }
    public string? Caption { get; }

    public static Result<BoardItem> Create(int order, MediaId media, string? caption = null)
    {
        if (order < 0)
            return Result<BoardItem>.Fail(new Error("board_item.order", "Board item order cannot be negative."));
        if (caption is not null && caption.Trim().Length > MaxCaption)
            return Result<BoardItem>.Fail(new Error("board_item.caption", $"Caption is at most {MaxCaption} chars."));

        return Result<BoardItem>.Ok(new BoardItem(
            order, media, string.IsNullOrWhiteSpace(caption) ? null : caption.Trim()));
    }
}

/// <summary>
/// A board: a titled folder of pictures the owner keeps with a piece - the characters' style
/// sheets of a film, its locations and style frames, a game's environments, UI and assets.
///
/// <para>A board may be empty, because the owner makes the folder first and fills it after; the
/// public page does not draw an empty one. A board may be kept private - reference material the
/// owner wants beside the piece but not on the page - and the public read drops it. Within a
/// board the pictures run contiguously from zero and each appears once, for the gallery's
/// reasons: a gap means a picture was lost upstream, and a repeat is a mistake.</para>
/// </summary>
public sealed record Board
{
    public const int MaxTitle = 60;
    public const int MaxItems = 60;

    private Board(Guid id, string title, int order, bool isPublic, IReadOnlyList<BoardItem> items)
    {
        Id = id;
        Title = title;
        Order = order;
        IsPublic = isPublic;
        Items = items;
    }

    public Guid Id { get; }
    public string Title { get; }
    public int Order { get; }
    public bool IsPublic { get; }
    public IReadOnlyList<BoardItem> Items { get; }

    public static Result<Board> Create(
        Guid id, string title, int order, IReadOnlyList<BoardItem> items, bool isPublic = true)
    {
        var name = (title ?? string.Empty).Trim();
        if (name.Length is 0 or > MaxTitle)
            return Fail(new Error("board.title", $"A board has a title of 1 to {MaxTitle} chars."));
        if (order < 0)
            return Fail(new Error("board.order", "Board order cannot be negative."));
        if (items.Count > MaxItems)
            return Fail(new Error("board.items", $"At most {MaxItems} pictures on one board."));

        var ordered = items.OrderBy(i => i.Order).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Order != i)
                return Fail(new Error("board.items_order", "Board item orders must be contiguous starting at 0."));
        }

        if (ordered.Select(i => i.Media).Distinct().Count() != ordered.Count)
            return Fail(new Error("board.items_duplicate", "Each picture may appear once on a board."));

        return Result<Board>.Ok(new Board(id == Guid.Empty ? Guid.NewGuid() : id, name, order, isPublic, ordered));
    }

    private static Result<Board> Fail(Error error) => Result<Board>.Fail(error);
}

/// <summary>
/// The boards a piece keeps, in the owner's order: one to twenty folders, each with its own
/// title, which must differ from the others' (two folders called "Characters" are one folder
/// with a mistake in it). The facet is additive like the rest: a film has its boards beside its
/// film facet, a game beside its game facet.
/// </summary>
public sealed record BoardsFacet : WorkFacet
{
    public const int MaxBoards = 20;

    private BoardsFacet(IReadOnlyList<Board> boards)
    {
        Boards = boards;
    }

    public override FacetKind Kind => FacetKind.Boards;

    public IReadOnlyList<Board> Boards { get; }

    public static Result<BoardsFacet> Create(IReadOnlyList<Board> boards)
    {
        if (boards.Count == 0)
            return Fail(new Error("facet.boards", "Boards need at least one board."));
        if (boards.Count > MaxBoards)
            return Fail(new Error("facet.boards", $"At most {MaxBoards} boards."));

        var ordered = boards.OrderBy(b => b.Order).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Order != i)
                return Fail(new Error("facet.boards_order", "Board orders must be contiguous starting at 0."));
        }

        if (ordered.Select(b => b.Title.ToUpperInvariant()).Distinct().Count() != ordered.Count)
            return Fail(new Error("facet.boards_duplicate", "Each board has its own title."));
        if (ordered.Select(b => b.Id).Distinct().Count() != ordered.Count)
            return Fail(new Error("facet.boards_duplicate", "Each board has its own id."));

        return Result<BoardsFacet>.Ok(new BoardsFacet(ordered));
    }

    private static Result<BoardsFacet> Fail(Error error) => Result<BoardsFacet>.Fail(error);
}
