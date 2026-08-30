using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class SequenceFacetTests
{
    private static readonly AspectRatio Wide = AspectRatio.Create(16, 9).Value;

    public static void Run()
    {
        Check.Section("Facets / sequence");
        SequenceFacetRules();

        Check.Section("Facets / sequence panels");
        PanelRules();
    }

    private static void SequenceFacetRules()
    {
        // Two images are a comparison. The third is what makes the order mean something.
        Check.Fails(SequenceFacet.Create(new[] { At(0, "1"), At(1, "2") }, Wide),
            "facet.panels", "a board of two panels rejected");
        Check.Fails(SequenceFacet.Create(Board(201), Wide),
            "facet.panels", "more than two hundred panels rejected");
        Check.Ok(SequenceFacet.Create(Board(3), Wide), "the smallest real sequence accepted");
        Check.Ok(SequenceFacet.Create(Board(200), Wide), "a two-hundred panel board accepted");

        Check.Fails(SequenceFacet.Create(new[] { At(0, "1"), At(2, "2"), At(3, "3") }, Wide),
            "facet.panels_order", "a gap in panel order rejected");
        Check.Fails(SequenceFacet.Create(new[] { At(1, "1"), At(2, "2"), At(3, "3") }, Wide),
            "facet.panels_order", "a board that does not start at zero rejected");

        // "Look at 12A" has to reach one panel and only one.
        Check.Fails(SequenceFacet.Create(new[] { At(0, "12A"), At(1, "12A"), At(2, "13") }, Wide),
            "facet.shot_number_duplicate", "two panels sharing a shot number rejected");
        Check.Fails(SequenceFacet.Create(new[] { At(0, "12a"), At(1, "12A"), At(2, "13") }, Wide),
            "facet.shot_number_duplicate", "shot numbers differing only in case rejected");

        Check.Fails(SequenceFacet.Create(Board(3), Wide, frameRate: 11),
            "facet.frame_rate", "a frame rate below twelve rejected");
        Check.Fails(SequenceFacet.Create(Board(3), Wide, frameRate: 61),
            "facet.frame_rate", "a frame rate above sixty rejected");
        Check.Ok(SequenceFacet.Create(Board(3), Wide, frameRate: 12), "twelve frames a second accepted");
        Check.Ok(SequenceFacet.Create(Board(3), Wide, frameRate: 60), "sixty frames a second accepted");

        Check.Fails(SequenceFacet.Create(Board(3), Wide, boardNote: new string('b', 601)),
            "facet.board_note", "an over-long board note rejected");
        Check.True(SequenceFacet.Create(Board(3), Wide, boardNote: "   ").Value.BoardNote is null,
            "a whitespace board note is stored as no note at all");

        var delivered = MediaId.New();
        var board = SequenceFacet.Create(
            new[]
            {
                Panel.Create(2, MediaId.New(), "12C", action: "The room goes dark.",
                    durationMs: 900, @out: Transition.FadeOut).Value,
                Panel.Create(0, MediaId.New(), "12A", slugline: "INT. WORKSHOP - NIGHT",
                    action: "She sets the lamp down on the bench.", dialogue: "It still runs.",
                    cameraNote: "slow push in", lensMm: 35, durationMs: 2400,
                    @out: Transition.MatchCut, deliveredShot: delivered).Value,
                Panel.Create(1, MediaId.New(), "12B", action: "The filament catches.",
                    lensMm: 85, durationMs: 1200, @out: Transition.Cut).Value
            },
            Wide, frameRate: 24, boardNote: "  Cut on the light, never on the line.  ");

        Check.Ok(board, "a fully described storyboard accepted");
        Check.True(board.Value.Kind == FacetKind.Sequence, "a sequence facet reports its kind");
        Check.True(board.Value.Panels.Count == 3, "the board keeps every panel it was given");
        Check.True(board.Value.Panels[0].ShotNumber == "12A",
            "panels are stored in order, not in the order they were passed");
        Check.True(board.Value.Aspect.Width == 16 && board.Value.Aspect.Height == 9,
            "one aspect ratio is held for the whole board");
        Check.True(board.Value.FrameRate == 24, "the animatic frame rate survives Create");
        Check.True(board.Value.BoardNote == "Cut on the light, never on the line.",
            "the board note is trimmed and kept");

        var first = board.Value.Panels[0];
        Check.True(first.Slugline == "INT. WORKSHOP - NIGHT" && first.CameraNote == "slow push in",
            "a panel keeps its slugline and camera note");
        Check.True(first.Action == "She sets the lamp down on the bench."
                   && first.Dialogue == "It still runs.",
            "a panel keeps its action and dialogue");
        Check.True(first.LensMm == 35 && first.DurationMs == 2400 && first.Out == Transition.MatchCut,
            "a panel keeps what the animatic and the shot list read");
        Check.True(first.DeliveredShot == delivered,
            "a panel keeps the delivered frame it became");
        Check.True(board.Value.Panels[1].DeliveredShot is null,
            "a panel that was never shot delivers nothing");
    }

    private static void PanelRules()
    {
        var image = MediaId.New();

        Check.Fails(Panel.Create(-1, image, "12A"), "panel.order", "a negative panel order rejected");
        Check.Fails(Panel.Create(0, image, " "), "panel.shot_number", "an unnumbered panel rejected");
        Check.Fails(Panel.Create(0, image, new string('1', 13)),
            "panel.shot_number", "an over-long shot number rejected");

        Check.Fails(Panel.Create(0, image, "12A", slugline: new string('s', 121)),
            "panel.slugline", "an over-long slugline rejected");
        Check.Fails(Panel.Create(0, image, "12A", action: new string('a', 401)),
            "panel.action", "an over-long action line rejected");
        Check.Fails(Panel.Create(0, image, "12A", dialogue: new string('d', 401)),
            "panel.dialogue", "over-long dialogue rejected");
        Check.Fails(Panel.Create(0, image, "12A", cameraNote: new string('c', 121)),
            "panel.camera_note", "an over-long camera note rejected");

        Check.Fails(Panel.Create(0, image, "12A", lensMm: 7),
            "panel.lens_mm", "a lens shorter than eight millimetres rejected");
        Check.Fails(Panel.Create(0, image, "12A", lensMm: 301),
            "panel.lens_mm", "a lens longer than three hundred millimetres rejected");
        Check.Ok(Panel.Create(0, image, "12A", lensMm: 8), "an eight millimetre lens accepted");
        Check.Ok(Panel.Create(0, image, "12A", lensMm: 300), "a three hundred millimetre lens accepted");

        Check.Fails(Panel.Create(0, image, "12A", durationMs: 99),
            "panel.duration_ms", "a panel held for under a tenth of a second rejected");
        Check.Fails(Panel.Create(0, image, "12A", durationMs: 60001),
            "panel.duration_ms", "a panel held for over a minute rejected");
        Check.Ok(Panel.Create(0, image, "12A", durationMs: 100), "the shortest holdable panel accepted");
        Check.Ok(Panel.Create(0, image, "12A", durationMs: 60000), "a full minute on one panel accepted");

        Check.Ok(Panel.Create(0, image, "12A"), "an image and a number are enough for a panel");

        var shot = MediaId.New();
        var panel = Panel.Create(4, image, "  12A  ", slugline: "  INT. WORKSHOP - NIGHT  ",
            action: "She sets the lamp down.", dialogue: "It still runs.",
            cameraNote: "slow push in", lensMm: 35, durationMs: 2400,
            @out: Transition.SmashCut, deliveredShot: shot);

        Check.Ok(panel, "a fully annotated panel accepted");
        Check.True(panel.Value.ShotNumber == "12A" && panel.Value.Slugline == "INT. WORKSHOP - NIGHT",
            "panel strings are trimmed on the way in");
        Check.True(panel.Value.Order == 4 && panel.Value.Image == image,
            "a panel keeps its place and its image");
        Check.True(panel.Value.DeliveredShot == shot && panel.Value.Image != shot,
            "the drawing and the frame it became are kept apart");
        Check.True(panel.Value.Out == Transition.SmashCut,
            "a panel keeps how it leaves for the next one");
        Check.True(Panel.Create(0, image, "12A", slugline: "   ").Value.Slugline is null,
            "a whitespace slugline is stored as no slugline at all");
    }

    private static Panel At(int order, string shotNumber) =>
        Panel.Create(order, MediaId.New(), shotNumber).Value;

    private static IReadOnlyList<Panel> Board(int count) =>
        Enumerable.Range(0, count).Select(i => At(i, $"{i + 1}")).ToList();
}
