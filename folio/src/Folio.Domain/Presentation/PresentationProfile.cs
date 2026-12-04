using Folio.Domain.Common;

namespace Folio.Domain.Presentation;

public sealed class PresentationProfile : AggregateRoot<PresentationProfileId>
{
#pragma warning disable CS8618 // EF Core materialization
    private PresentationProfile() { }
#pragma warning restore CS8618

    private PresentationProfile(
        PresentationProfileId id, PortfolioId portfolioId, string name,
        ThemePalette light, ThemePalette? dark,
        FontFamily heading, FontFamily body, TypeScale typeScale,
        SpacingScale spacing, RadiusScale radius, MotionTokens motion,
        ColorScheme defaultScheme, ButtonFill primaryFill) : base(id)
    {
        PortfolioId = portfolioId;
        Name = name;
        Light = light;
        Dark = dark;
        Heading = heading;
        Body = body;
        TypeScale = typeScale;
        Spacing = spacing;
        Radius = radius;
        Motion = motion;
        DefaultScheme = defaultScheme;
        PrimaryFill = primaryFill;
    }

    public PortfolioId PortfolioId { get; private set; }
    public string Name { get; private set; }
    public ThemePalette Light { get; private set; }
    public ThemePalette? Dark { get; private set; }
    public FontFamily Heading { get; private set; }
    public FontFamily Body { get; private set; }
    public TypeScale TypeScale { get; private set; }
    public SpacingScale Spacing { get; private set; }
    public RadiusScale Radius { get; private set; }
    public MotionTokens Motion { get; private set; }

    /// <summary>The palette a reader sees before choosing one in the header.</summary>
    public ColorScheme DefaultScheme { get; private set; } = ColorScheme.Light;

    /// <summary>What fills the primary button: the title ink, or the accent.</summary>
    public ButtonFill PrimaryFill { get; private set; } = ButtonFill.Ink;

    public static Result<PresentationProfile> Create(
        PortfolioId portfolioId, string name,
        ThemePalette light, ThemePalette? dark,
        FontFamily heading, FontFamily body, TypeScale typeScale,
        SpacingScale spacing, RadiusScale radius, MotionTokens motion,
        ColorScheme defaultScheme = ColorScheme.Light, ButtonFill primaryFill = ButtonFill.Ink)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
            return Result<PresentationProfile>.Fail(new Error("theme.name", "Theme name is required (max 60 chars)."));
        var colours = CheckColours(light, dark, defaultScheme, primaryFill);
        if (colours.IsFailure) return Result<PresentationProfile>.Fail(colours.Error);
        return Result<PresentationProfile>.Ok(new PresentationProfile(
            PresentationProfileId.New(), portfolioId, name.Trim(),
            light, dark, heading, body, typeScale, spacing, radius, motion, defaultScheme, primaryFill));
    }

    public Result Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
            return Result.Fail(new Error("theme.name", "Theme name is required (max 60 chars)."));
        Name = name.Trim();
        return Result.Ok();
    }

    /// <summary>
    /// The palettes and how the site uses them, in one step: a theme that drops its dark palette
    /// and stops opening dark in the same edit is valid, and checking the two halves apart would
    /// refuse it.
    /// </summary>
    public Result UpdateColours(
        ThemePalette light, ThemePalette? dark, ColorScheme defaultScheme, ButtonFill primaryFill, IDateTimeProvider clock)
    {
        var colours = CheckColours(light, dark, defaultScheme, primaryFill);
        if (colours.IsFailure) return colours;
        Light = light;
        Dark = dark;
        DefaultScheme = defaultScheme;
        PrimaryFill = primaryFill;
        Raise(new PresentationProfileChanged(Id, PortfolioId, clock.UtcNow));
        return Result.Ok();
    }

    /// <summary>
    /// The two rules the palettes owe the scheme and the button.
    ///
    /// <para>A theme that opens dark, or follows a device set to dark, is first seen in its dark
    /// palette; without one, that first sight is the built-in night rather than the owner's.</para>
    ///
    /// <para>A label on a filled accent is body-size text, so it owes 4.5:1 (WCAG AA), more than
    /// the 3:1 the accent owes the page. The site writes it in near-black or white, whichever reads
    /// better; an accent in the mid-grey band between them reaches 4.5:1 with neither.</para>
    /// </summary>
    private static Result CheckColours(ThemePalette light, ThemePalette? dark, ColorScheme scheme, ButtonFill fill)
    {
        if (scheme != ColorScheme.Light && dark is null)
            return Result.Fail(new Error("theme.scheme_palette",
                "A theme that opens dark, or follows the reader's device, needs colours for dark mode; add them, or let it open light."));
        if (fill == ButtonFill.Accent
            && (light.AccentLabelContrast < 4.5 || (dark is not null && dark.AccentLabelContrast < 4.5)))
            return Result.Fail(new Error("theme.button_contrast",
                "A label on the accent must reach 4.5:1 and neither near-black nor white does on this accent; choose a lighter or darker accent, or fill the button with ink."));
        return Result.Ok();
    }

    public Result UpdateTypography(FontFamily heading, FontFamily body, TypeScale typeScale, IDateTimeProvider clock)
    {
        Heading = heading;
        Body = body;
        TypeScale = typeScale;
        Raise(new PresentationProfileChanged(Id, PortfolioId, clock.UtcNow));
        return Result.Ok();
    }

    public Result UpdateScales(SpacingScale spacing, RadiusScale radius, IDateTimeProvider clock)
    {
        Spacing = spacing;
        Radius = radius;
        Raise(new PresentationProfileChanged(Id, PortfolioId, clock.UtcNow));
        return Result.Ok();
    }

    public Result UpdateMotion(MotionTokens motion, IDateTimeProvider clock)
    {
        Motion = motion;
        Raise(new PresentationProfileChanged(Id, PortfolioId, clock.UtcNow));
        return Result.Ok();
    }
}
