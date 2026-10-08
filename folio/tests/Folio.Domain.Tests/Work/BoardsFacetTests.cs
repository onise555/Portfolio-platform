using Folio.Domain.Common;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class BoardsFacetTests
{
    public static void Run()
    {
        Check.Section("Facets / boards");
        BoardItemRules();
        BoardRules();
        BoardsFacetRules();
    }

    private static void BoardItemRules()
    {
        Check.Fails(BoardItem.Create(-1, MediaId.New()),
            "board_item.order", "a negative board item order rejected");
        Check.Fails(BoardItem.Create(0, MediaId.New(), new string('c', 201)),
            "board_item.caption", "an over-long caption rejected");
        Check.Ok(BoardItem.Create(0, MediaId.New(), new string('c', 200)),
            "a caption at the limit accepted");
        Check.True(BoardItem.Create(0, MediaId.New(), "   ").Value.Caption is null,
            "a whitespace caption is stored as no caption");
        Check.True(BoardItem.Create(0, MediaId.New(), "  The keeper, front  ").Value.Caption == "The keeper, front",
            "a caption is trimmed");
    }

    private static void BoardRules()
    {
        Check.Fails(Board.Create(Guid.NewGuid(), "", 0, Array.Empty<BoardItem>()),
            "board.title", "a board with no title rejected");
        Check.Fails(Board.Create(Guid.NewGuid(), new string('t', 61), 0, Array.Empty<BoardItem>()),
            "board.title", "an over-long board title rejected");
        Check.Fails(Board.Create(Guid.NewGuid(), "Characters", -1, Array.Empty<BoardItem>()),
            "board.order", "a negative board order rejected");

        // The owner makes the folder first and fills it after.
        Check.Ok(Board.Create(Guid.NewGuid(), "Characters", 0, Array.Empty<BoardItem>()),
            "an empty board accepted");
        Check.Fails(Board.Create(Guid.NewGuid(), "Characters", 0, Enumerable.Range(0, 61).Select(Item).ToList()),
            "board.items", "more than sixty pictures on one board rejected");
        Check.Ok(Board.Create(Guid.NewGuid(), "Characters", 0, Enumerable.Range(0, 60).Select(Item).ToList()),
            "sixty pictures accepted");

        Check.Fails(Board.Create(Guid.NewGuid(), "Characters", 0, new[] { Item(0), Item(2) }),
            "board.items_order", "a gap in board item order rejected");
        Check.Fails(Board.Create(Guid.NewGuid(), "Characters", 0, new[] { Item(1) }),
            "board.items_order", "a board that does not start at zero rejected");

        var media = MediaId.New();
        Check.Fails(Board.Create(Guid.NewGuid(), "Characters", 0, new[]
            {
                BoardItem.Create(0, media).Value,
                BoardItem.Create(1, media).Value
            }),
            "board.items_duplicate", "the same picture twice on one board rejected");

        // A private board is the owner's reference material, kept beside the piece.
        var kept = Board.Create(Guid.NewGuid(), "  Style frames ", 1, new[] { Item(0) }, isPublic: false).Value;
        Check.True(kept.Title == "Style frames" && !kept.IsPublic, "a board keeps its trimmed title and its privacy");
        Check.True(Board.Create(Guid.Empty, "Locations", 0, Array.Empty<BoardItem>()).Value.Id != Guid.Empty,
            "a board without an id is given one");
    }

    private static void BoardsFacetRules()
    {
        Check.Fails(BoardsFacet.Create(Array.Empty<Board>()),
            "facet.boards", "a boards facet with no board rejected");
        Check.Fails(BoardsFacet.Create(Enumerable.Range(0, 21).Select(i => Named($"Board {i}", i)).ToList()),
            "facet.boards", "more than twenty boards rejected");
        Check.Ok(BoardsFacet.Create(Enumerable.Range(0, 20).Select(i => Named($"Board {i}", i)).ToList()),
            "twenty boards accepted");

        Check.Fails(BoardsFacet.Create(new[] { Named("Characters", 0), Named("Locations", 2) }),
            "facet.boards_order", "a gap in board order rejected");
        Check.Fails(BoardsFacet.Create(new[] { Named("Characters", 0), Named("characters", 1) }),
            "facet.boards_duplicate", "two boards with the same title rejected, whatever the case");

        var id = Guid.NewGuid();
        Check.Fails(BoardsFacet.Create(new[]
            {
                Board.Create(id, "Characters", 0, Array.Empty<BoardItem>()).Value,
                Board.Create(id, "Locations", 1, Array.Empty<BoardItem>()).Value
            }),
            "facet.boards_duplicate", "two boards with the same id rejected");

        var facet = BoardsFacet.Create(new[] { Named("Locations", 1), Named("Characters", 0) }).Value;
        Check.True(facet.Kind == FacetKind.Boards, "the facet knows its kind");
        Check.True(facet.Boards[0].Title == "Characters", "boards come out in their order");
    }

    private static BoardItem Item(int order) => BoardItem.Create(order, MediaId.New()).Value;

    private static Board Named(string title, int order) =>
        Board.Create(Guid.NewGuid(), title, order, new[] { Item(0) }).Value;
}
