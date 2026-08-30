using Folio.Domain.Common;
using Folio.Domain.Composition;

namespace Folio.Domain.Work.Facets;

/// <summary>
/// How one panel leaves for the next. Recording it costs a single field and is what lets the
/// board be played rather than only read: without it an animatic can show the panels in order
/// but not the joins between them, which is where most of a sequence's rhythm lives.
/// </summary>
public enum Transition { Cut, Dissolve, FadeIn, FadeOut, Wipe, MatchCut, SmashCut }

/// <summary>
/// One frame of a storyboard, described the way a crew needs it: where it sits in the sequence,
/// which image it is, and the shot number people say out loud.
///
/// <para>Everything past the number is optional, because boards are drawn before they are
/// annotated. An image with a number is already a usable panel; slugline, action, dialogue, lens
/// and duration arrive as the shot is worked out, and the board stays valid the whole way.</para>
///
/// <para><see cref="DeliveredShot"/> is the panel's other half: the final frame this drawing
/// became. Keeping it on the panel rather than in a second list beside the board is what stops
/// the two drifting apart, and it is the field the plan-versus-result view is built from.</para>
/// </summary>
public sealed record Panel
{
    public const int MaxShotNumber = 12;
    public const int MaxSlugline = 120;
    public const int MaxAction = 400;
    public const int MaxDialogue = 400;
    public const int MaxCameraNote = 120;

    private Panel(
        int order, MediaId image, string shotNumber, string? slugline, string? action,
        string? dialogue, string? cameraNote, int? lensMm, int? durationMs,
        Transition? @out, MediaId? deliveredShot)
    {
        Order = order;
        Image = image;
        ShotNumber = shotNumber;
        Slugline = slugline;
        Action = action;
        Dialogue = dialogue;
        CameraNote = cameraNote;
        LensMm = lensMm;
        DurationMs = durationMs;
        Out = @out;
        DeliveredShot = deliveredShot;
    }

    public int Order { get; }
    public MediaId Image { get; }
    public string ShotNumber { get; }
    public string? Slugline { get; }
    public string? Action { get; }
    public string? Dialogue { get; }
    public string? CameraNote { get; }
    public int? LensMm { get; }
    public int? DurationMs { get; }
    public Transition? Out { get; }
    public MediaId? DeliveredShot { get; }

    public static Result<Panel> Create(
        int order,
        MediaId image,
        string shotNumber,
        string? slugline = null,
        string? action = null,
        string? dialogue = null,
        string? cameraNote = null,
        int? lensMm = null,
        int? durationMs = null,
        Transition? @out = null,
        MediaId? deliveredShot = null)
    {
        if (order < 0)
            return Fail(new Error("panel.order", "Panel order cannot be negative."));

        // Short because it is spoken and written in a margin. "12A" is the whole convention, and
        // a field long enough to hold a sentence invites one to be put there instead.
        if (string.IsNullOrWhiteSpace(shotNumber) || shotNumber.Trim().Length > MaxShotNumber)
            return Fail(new Error("panel.shot_number",
                $"Shot number is required (max {MaxShotNumber} chars)."));

        if (slugline is not null && slugline.Trim().Length > MaxSlugline)
            return Fail(new Error("panel.slugline", $"Slugline is at most {MaxSlugline} chars."));

        if (action is not null && action.Trim().Length > MaxAction)
            return Fail(new Error("panel.action", $"Action is at most {MaxAction} chars."));

        if (dialogue is not null && dialogue.Trim().Length > MaxDialogue)
            return Fail(new Error("panel.dialogue", $"Dialogue is at most {MaxDialogue} chars."));

        if (cameraNote is not null && cameraNote.Trim().Length > MaxCameraNote)
            return Fail(new Error("panel.camera_note",
                $"Camera note is at most {MaxCameraNote} chars."));

        // Real focal lengths only. Outside this range the number is a typo rather than a lens,
        // and a shot list carrying typos is one nobody on set trusts again.
        if (lensMm is not null and (< 8 or > 300))
            return Fail(new Error("panel.lens_mm", "Lens must be between 8 and 300 mm."));

        // Duration is what makes the board playable, so it is bounded by what one panel can
        // plausibly hold on screen: a tenth of a second at the low end, a minute at the high.
        if (durationMs is not null and (< 100 or > 60000))
            return Fail(new Error("panel.duration_ms",
                "Duration must be between 100 and 60000 ms."));

        return Result<Panel>.Ok(new Panel(
            order, image, shotNumber.Trim(), Clean(slugline), Clean(action), Clean(dialogue),
            Clean(cameraNote), lensMm, durationMs, @out, deliveredShot));
    }

    private static Result<Panel> Fail(Error error) => Result<Panel>.Fail(error);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// A storyboard: the panels a sequence was planned in, held in order, at one aspect ratio, with
/// the shot numbers a room full of people can point at.
///
/// <para>This is the facet that turns a gallery of images into evidence. A gallery can be
/// scrolled and nothing more. The same images structured this way answer four questions without
/// being entered four times: the board as drawn; the board against what was delivered, panel by
/// panel, because every panel carries its own <see cref="Panel.DeliveredShot"/>; an animatic,
/// from <see cref="Panel.DurationMs"/> and <see cref="Panel.Out"/>; and a printable shot list,
/// from the numbers, sluglines and lenses. One field for the finished frame buys the second and
/// third of those outright, which is the argument for structure over a folder of pictures.</para>
///
/// <para>Three panels is the floor, deliberately. Two images are a comparison, a before and an
/// after; the third is where an order starts to carry meaning and the board becomes a sequence
/// rather than a pair.</para>
/// </summary>
public sealed record SequenceFacet : WorkFacet
{
    public const int MinPanels = 3;
    public const int MaxPanels = 200;
    public const int MaxBoardNote = 600;

    private SequenceFacet(
        IReadOnlyList<Panel> panels, AspectRatio aspect, int? frameRate, string? boardNote)
    {
        Panels = panels;
        Aspect = aspect;
        FrameRate = frameRate;
        BoardNote = boardNote;
    }

    public override FacetKind Kind => FacetKind.Sequence;

    public IReadOnlyList<Panel> Panels { get; }
    public AspectRatio Aspect { get; }
    public int? FrameRate { get; }
    public string? BoardNote { get; }

    public static Result<SequenceFacet> Create(
        IReadOnlyList<Panel> panels,
        AspectRatio aspect,
        int? frameRate = null,
        string? boardNote = null)
    {
        // Sorted before contiguity is checked, exactly as GameFacet sorts its system notes. A
        // board is assembled by adding panels, not by keeping a list tidy, so the order the
        // panels arrive in says nothing about whether the board itself has a hole in it.
        var ordered = panels.OrderBy(p => p.Order).ToList();

        if (ordered.Count < MinPanels)
            return Fail(new Error("facet.panels",
                $"A sequence needs at least {MinPanels} panels."));
        if (ordered.Count > MaxPanels)
            return Fail(new Error("facet.panels", $"At most {MaxPanels} panels."));

        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].Order != i)
                return Fail(new Error("facet.panels_order",
                    "Panel orders must be contiguous starting at 0."));
        }

        // The shot number is how the board is referred to out loud: "look at 12A" has to reach
        // one panel and only one. Two panels sharing a number takes that away, and being
        // referenceable in conversation is the thing a gallery of the same images cannot do.
        // Case is ignored because nobody hears it.
        if (ordered.Select(p => p.ShotNumber).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            != ordered.Count)
            return Fail(new Error("facet.shot_number_duplicate", "Shot numbers must be unique."));

        // Below twelve the animatic reads as slides rather than film; above sixty it claims a
        // delivery format no board is ever cut at.
        if (frameRate is not null and (< 12 or > 60))
            return Fail(new Error("facet.frame_rate", "Frame rate must be between 12 and 60."));

        if (boardNote is not null && boardNote.Trim().Length > MaxBoardNote)
            return Fail(new Error("facet.board_note",
                $"Board note is at most {MaxBoardNote} chars."));

        return Result<SequenceFacet>.Ok(new SequenceFacet(
            ordered, aspect, frameRate, Clean(boardNote)));
    }

    private static Result<SequenceFacet> Fail(Error error) => Result<SequenceFacet>.Fail(error);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
