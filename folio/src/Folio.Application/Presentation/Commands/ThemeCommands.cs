using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Presentation;

namespace Folio.Application.Presentation;

public sealed record ThemePayload(
    PaletteDto Light, PaletteDto? Dark, FontDto Heading, FontDto Body,
    IReadOnlyList<int> TypeScale, IReadOnlyList<int> Spacing, IReadOnlyList<int> Radius,
    MotionTokensDto Motion,
    // Optional: a theme sent without them opens light with the ink button, as every theme did
    // before they existed.
    string? DefaultScheme = null, string? PrimaryFill = null);

public sealed record CreateThemeCommand(Guid ActorId, Guid PortfolioId, string Name, ThemePayload Theme)
    : ICommand<Guid>;

public sealed record UpdateThemeCommand(Guid ActorId, Guid ThemeId, string Name, ThemePayload Theme)
    : ICommand<bool>;

public sealed record DeleteThemeCommand(Guid ActorId, Guid ThemeId) : ICommand<bool>;

/// <summary>
/// Builds every theme value object, surfacing the first invariant that fails — including the
/// contrast checks, which is where a hand-picked palette usually dies.
/// </summary>
/// <summary>
/// Payload to domain, in one place. Public rather than internal because the snapshot restorer
/// lives in infrastructure and must build a theme the same way the endpoints do - a second mapper
/// would be a second set of rules, and the one that ran less often would be the one that was wrong.
/// </summary>
public static class ThemeBuilder
{
    /// <summary>
    /// The error a missing piece of a theme answers with.
    ///
    /// <para>These DTOs are positional records whose members are declared non-nullable, and
    /// System.Text.Json does not enforce that: a body naming the properties differently - or
    /// omitting a nested object entirely - deserialises to a record full of nulls, and the first
    /// dereference is a NullReferenceException the handler turns into a 500. The contract says
    /// the field is required and the runtime does not, which is the same gap as any other field
    /// that reads as finished and is not.</para>
    ///
    /// <para>A caller who sends the wrong shape has made a mistake, and a mistake in a request is
    /// a 400 that names the part that was missing - not an unhandled exception and a trace id.</para>
    /// </summary>
    private static Error Missing(string part) =>
        new Error("theme.incomplete", $"The theme is missing its {part}.");

    /// <summary>No theme in the body at all - the commonest shape mistake, and the one that used
    /// to answer 500.</summary>
    public static readonly Error MissingTheme =
        new Error("theme.incomplete", "The request carries no theme.");

    public static Result<ThemePalette> Palette(PaletteDto? d)
    {
        if (d is null) return Result<ThemePalette>.Fail(Missing("palette"));

        var colors = new[] { d.Background, d.Surface, d.Text, d.MutedText, d.Accent, d.Border };
        var parsed = new Color[colors.Length];

        for (var i = 0; i < colors.Length; i++)
        {
            var color = Color.FromHex(colors[i]);
            if (color.IsFailure) return Result<ThemePalette>.Fail(color.Error);
            parsed[i] = color.Value;
        }

        return ThemePalette.Create(parsed[0], parsed[1], parsed[2], parsed[3], parsed[4], parsed[5]);
    }

    public static Result<FontFamily> Font(FontDto? d)
    {
        if (d is null) return Result<FontFamily>.Fail(Missing("typeface"));

        var fallback = Mapping.ToEnum<FontFallback>(d.Fallback, "font.fallback");
        return fallback.IsFailure
            ? Result<FontFamily>.Fail(fallback.Error)
            : FontFamily.Create(d.Name, fallback.Value);
    }

    /// <summary>The palette a reader first sees; absent is the day, as before the field existed.</summary>
    public static Result<ColorScheme> Scheme(string? value)
    {
        var parsed = Mapping.ToOptionalEnum<ColorScheme>(value, "theme.scheme");
        return parsed.IsFailure
            ? Result<ColorScheme>.Fail(parsed.Error)
            : Result<ColorScheme>.Ok(parsed.Value ?? ColorScheme.Light);
    }

    /// <summary>What fills the primary button; absent is the ink, as before the field existed.</summary>
    public static Result<ButtonFill> Fill(string? value)
    {
        var parsed = Mapping.ToOptionalEnum<ButtonFill>(value, "theme.button");
        return parsed.IsFailure
            ? Result<ButtonFill>.Fail(parsed.Error)
            : Result<ButtonFill>.Ok(parsed.Value ?? ButtonFill.Ink);
    }

    public static Result<MotionTokens> Motion(MotionTokensDto? d)
    {
        if (d is null) return Result<MotionTokens>.Fail(Missing("motion tokens"));

        var small = Duration.Create(d.SmallMs);
        if (small.IsFailure) return Result<MotionTokens>.Fail(small.Error);

        var medium = Duration.Create(d.MediumMs);
        if (medium.IsFailure) return Result<MotionTokens>.Fail(medium.Error);

        var large = Duration.Create(d.LargeMs);
        if (large.IsFailure) return Result<MotionTokens>.Fail(large.Error);

        var easing = d.Easing?.Trim().ToLowerInvariant() switch
        {
            "linear" => Easing.Linear,
            "emphasized" => Easing.Emphasized,
            _ => Easing.Standard
        };

        var intensity = Mapping.ToEnum<MotionIntensity>(d.Intensity, "motion.intensity");
        return intensity.IsFailure
            ? Result<MotionTokens>.Fail(intensity.Error)
            : MotionTokens.Create(small.Value, medium.Value, large.Value, easing, intensity.Value);
    }
}

public sealed class CreateThemeHandler : ICommandHandler<CreateThemeCommand, Guid>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IPresentationProfileRepository _themes;
    private readonly IUnitOfWork _uow;

    public CreateThemeHandler(
        IPortfolioRepository portfolios, IPresentationProfileRepository themes, IUnitOfWork uow)
    {
        _portfolios = portfolios;
        _themes = themes;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateThemeCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        // The payload itself, before anything inside it. ThemePayload is declared non-nullable on
        // the request and System.Text.Json does not enforce that: a body that omits "theme", or
        // spells it differently, arrives here as null and the next line is a
        // NullReferenceException the caller sees as a 500 with a trace id. A request in the wrong
        // shape is a mistake worth naming, not an outage worth reporting.
        if (c.Theme is null) return Result<Guid>.Fail(ThemeBuilder.MissingTheme);

        var light = ThemeBuilder.Palette(c.Theme.Light);
        if (light.IsFailure) return Result<Guid>.Fail(light.Error);

        ThemePalette? dark = null;
        if (c.Theme.Dark is not null)
        {
            var parsed = ThemeBuilder.Palette(c.Theme.Dark);
            if (parsed.IsFailure) return Result<Guid>.Fail(parsed.Error);
            dark = parsed.Value;
        }

        var heading = ThemeBuilder.Font(c.Theme.Heading);
        if (heading.IsFailure) return Result<Guid>.Fail(heading.Error);

        var body = ThemeBuilder.Font(c.Theme.Body);
        if (body.IsFailure) return Result<Guid>.Fail(body.Error);

        var typeScale = TypeScale.Create(c.Theme.TypeScale);
        if (typeScale.IsFailure) return Result<Guid>.Fail(typeScale.Error);

        var spacing = SpacingScale.Create(c.Theme.Spacing);
        if (spacing.IsFailure) return Result<Guid>.Fail(spacing.Error);

        var radius = RadiusScale.Create(c.Theme.Radius);
        if (radius.IsFailure) return Result<Guid>.Fail(radius.Error);

        var motion = ThemeBuilder.Motion(c.Theme.Motion);
        if (motion.IsFailure) return Result<Guid>.Fail(motion.Error);

        var scheme = ThemeBuilder.Scheme(c.Theme.DefaultScheme);
        if (scheme.IsFailure) return Result<Guid>.Fail(scheme.Error);

        var fill = ThemeBuilder.Fill(c.Theme.PrimaryFill);
        if (fill.IsFailure) return Result<Guid>.Fail(fill.Error);

        var theme = PresentationProfile.Create(portfolio.Value.Id, c.Name, light.Value, dark,
            heading.Value, body.Value, typeScale.Value, spacing.Value, radius.Value, motion.Value,
            scheme.Value, fill.Value);
        if (theme.IsFailure) return Result<Guid>.Fail(theme.Error);

        _themes.Add(theme.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(theme.Value.Id.Value);
    }
}

public sealed class UpdateThemeHandler : ICommandHandler<UpdateThemeCommand, bool>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IPresentationProfileRepository _themes;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public UpdateThemeHandler(
        IPortfolioRepository portfolios, IPresentationProfileRepository themes,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _themes = themes;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(UpdateThemeCommand c, CancellationToken ct)
    {
        if (c.Theme is null) return Result<bool>.Fail(ThemeBuilder.MissingTheme);

        var theme = await _themes.GetById(new PresentationProfileId(c.ThemeId), ct);
        if (theme is null) return Result<bool>.Fail(ApplicationErrors.ThemeNotFound);

        var portfolio = await PortfolioAccess.ForOwner(_portfolios, theme.PortfolioId.Value, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<bool>.Fail(portfolio.Error);

        var light = ThemeBuilder.Palette(c.Theme.Light);
        if (light.IsFailure) return Result<bool>.Fail(light.Error);

        ThemePalette? dark = null;
        if (c.Theme.Dark is not null)
        {
            var parsed = ThemeBuilder.Palette(c.Theme.Dark);
            if (parsed.IsFailure) return Result<bool>.Fail(parsed.Error);
            dark = parsed.Value;
        }

        var heading = ThemeBuilder.Font(c.Theme.Heading);
        if (heading.IsFailure) return Result<bool>.Fail(heading.Error);

        var body = ThemeBuilder.Font(c.Theme.Body);
        if (body.IsFailure) return Result<bool>.Fail(body.Error);

        var typeScale = TypeScale.Create(c.Theme.TypeScale);
        if (typeScale.IsFailure) return Result<bool>.Fail(typeScale.Error);

        var spacing = SpacingScale.Create(c.Theme.Spacing);
        if (spacing.IsFailure) return Result<bool>.Fail(spacing.Error);

        var radius = RadiusScale.Create(c.Theme.Radius);
        if (radius.IsFailure) return Result<bool>.Fail(radius.Error);

        var motion = ThemeBuilder.Motion(c.Theme.Motion);
        if (motion.IsFailure) return Result<bool>.Fail(motion.Error);

        var scheme = ThemeBuilder.Scheme(c.Theme.DefaultScheme);
        if (scheme.IsFailure) return Result<bool>.Fail(scheme.Error);

        var fill = ThemeBuilder.Fill(c.Theme.PrimaryFill);
        if (fill.IsFailure) return Result<bool>.Fail(fill.Error);

        var renamed = theme.Rename(c.Name);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        // Checked rather than fire-and-forget: these return Result, and a silently discarded
        // failure here would leave the theme half-updated with the caller told it succeeded.
        var applied = new[]
        {
            theme.UpdateColours(light.Value, dark, scheme.Value, fill.Value, _clock),
            theme.UpdateTypography(heading.Value, body.Value, typeScale.Value, _clock),
            theme.UpdateScales(spacing.Value, radius.Value, _clock),
            theme.UpdateMotion(motion.Value, _clock)
        };

        var failure = applied.FirstOrDefault(r => r.IsFailure);
        if (failure is not null) return Result<bool>.Fail(failure.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DeleteThemeHandler : ICommandHandler<DeleteThemeCommand, bool>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IPresentationProfileRepository _themes;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public DeleteThemeHandler(
        IPortfolioRepository portfolios, IPresentationProfileRepository themes,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _themes = themes;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(DeleteThemeCommand c, CancellationToken ct)
    {
        var theme = await _themes.GetById(new PresentationProfileId(c.ThemeId), ct);
        if (theme is null) return Result<bool>.Fail(ApplicationErrors.ThemeNotFound);

        var portfolio = await PortfolioAccess.ForOwner(_portfolios, theme.PortfolioId.Value, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<bool>.Fail(portfolio.Error);

        // Detach it first, otherwise the portfolio would point at a theme that no longer exists.
        if (portfolio.Value.ThemeId == theme.Id)
            portfolio.Value.SetTheme(null, _clock);

        _themes.Remove(theme);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
