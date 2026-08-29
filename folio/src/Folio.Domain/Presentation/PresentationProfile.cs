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
        SpacingScale spacing, RadiusScale radius, MotionTokens motion) : base(id)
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

    public static Result<PresentationProfile> Create(
        PortfolioId portfolioId, string name,
        ThemePalette light, ThemePalette? dark,
        FontFamily heading, FontFamily body, TypeScale typeScale,
        SpacingScale spacing, RadiusScale radius, MotionTokens motion)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
            return Result<PresentationProfile>.Fail(new Error("theme.name", "Theme name is required (max 60 chars)."));
        return Result<PresentationProfile>.Ok(new PresentationProfile(
            PresentationProfileId.New(), portfolioId, name.Trim(),
            light, dark, heading, body, typeScale, spacing, radius, motion));
    }

    public Result Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
            return Result.Fail(new Error("theme.name", "Theme name is required (max 60 chars)."));
        Name = name.Trim();
        return Result.Ok();
    }

    public Result UpdatePalettes(ThemePalette light, ThemePalette? dark, IDateTimeProvider clock)
    {
        Light = light;
        Dark = dark;
        Raise(new PresentationProfileChanged(Id, PortfolioId, clock.UtcNow));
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
