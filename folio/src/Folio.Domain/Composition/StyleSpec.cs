using Folio.Domain.Common;

namespace Folio.Domain.Composition;

public sealed record StyleSpec
{
    public const int MaxFontStep = 9;
    public const int MaxSpaceStep = 11;
    public const int MaxRadiusStep = 7;
    public const int MaxShadowStep = 4;
    public const int MinWidthPx = 240;
    public const int MaxWidthPxLimit = 1920;

    private StyleSpec(
        SemanticTag tag, int? fontStep, ColorRole? textRole, ColorRole? backgroundRole,
        int? paddingStep, int? marginStep, int? radiusStep, int? shadowStep,
        int? maxWidthPx, Alignment? align)
    {
        Tag = tag;
        FontStep = fontStep;
        TextRole = textRole;
        BackgroundRole = backgroundRole;
        PaddingStep = paddingStep;
        MarginStep = marginStep;
        RadiusStep = radiusStep;
        ShadowStep = shadowStep;
        MaxWidthPx = maxWidthPx;
        Align = align;
    }

    public SemanticTag Tag { get; }
    public int? FontStep { get; }
    public ColorRole? TextRole { get; }
    public ColorRole? BackgroundRole { get; }
    public int? PaddingStep { get; }
    public int? MarginStep { get; }
    public int? RadiusStep { get; }
    public int? ShadowStep { get; }
    public int? MaxWidthPx { get; }
    public Alignment? Align { get; }

    public static Result<StyleSpec> Create(
        SemanticTag tag = SemanticTag.Div, int? fontStep = null,
        ColorRole? textRole = null, ColorRole? backgroundRole = null,
        int? paddingStep = null, int? marginStep = null, int? radiusStep = null,
        int? shadowStep = null, int? maxWidthPx = null, Alignment? align = null)
    {
        if (fontStep is < 0 or > MaxFontStep)
            return Result<StyleSpec>.Fail(new Error("style.font_step", $"Font step must be 0..{MaxFontStep}."));
        if (paddingStep is < 0 or > MaxSpaceStep || marginStep is < 0 or > MaxSpaceStep)
            return Result<StyleSpec>.Fail(new Error("style.space_step", $"Spacing steps must be 0..{MaxSpaceStep}."));
        if (radiusStep is < 0 or > MaxRadiusStep)
            return Result<StyleSpec>.Fail(new Error("style.radius_step", $"Radius step must be 0..{MaxRadiusStep}."));
        if (shadowStep is < 0 or > MaxShadowStep)
            return Result<StyleSpec>.Fail(new Error("style.shadow_step", $"Shadow step must be 0..{MaxShadowStep}."));
        if (maxWidthPx is < MinWidthPx or > MaxWidthPxLimit)
            return Result<StyleSpec>.Fail(new Error("style.max_width",
                $"Max width must be {MinWidthPx}..{MaxWidthPxLimit} px."));
        if (textRole is not null && backgroundRole is not null && textRole == backgroundRole)
            return Result<StyleSpec>.Fail(new Error("style.same_role",
                "Text and background cannot use the same color role."));

        return Result<StyleSpec>.Ok(new StyleSpec(
            tag, fontStep, textRole, backgroundRole, paddingStep, marginStep,
            radiusStep, shadowStep, maxWidthPx, align));
    }
}
