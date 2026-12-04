using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Presentation;
using Folio.Domain.Common;
using Folio.Domain.Presentation;
using Folio.Infrastructure.Persistence;

namespace Folio.Infrastructure.Content;

/// <summary>
/// Puts a stored theme back.
///
/// <para>BUILD-PLAN L8, and <c>PortfolioContent</c>'s own comment is the argument for it: a
/// portfolio snapshot deliberately leaves the theme out, because the theme is a separate
/// aggregate the owner may have edited since. That is right for the portfolio, and it left the
/// one thing that changes every page at once with no history at all — a palette edited badly on a
/// Friday could not be put back.</para>
///
/// <para>The payload is a <see cref="ThemeDto"/>: the same shape the API already emits and
/// accepts, so a snapshot needs no serialisation format of its own and cannot drift from the one
/// the endpoints use. Its <c>Id</c> and <c>PortfolioId</c> are ignored on the way back in —
/// restoring a theme must not move it to a different portfolio, and it is already on the one it
/// belongs to.</para>
///
/// <para>Applied through the aggregate's own methods rather than over its fields, for the reason
/// the other two restorers give: a palette that failed its contrast rule when it was written
/// would fail it again coming back, and a restore that skipped the check would put an unreadable
/// page live under the name of an undo.</para>
/// </summary>
public sealed class ThemeContentRestorer : IThemeContentRestorer
{
    private readonly IDateTimeProvider _clock;

    public ThemeContentRestorer(IDateTimeProvider clock) => _clock = clock;

    public static string Capture(PresentationProfile profile) =>
        JsonStore.WriteObject(EngagementProjection.ToDto(profile));

    public Result Restore(PresentationProfile profile, string payload)
    {
        var stored = JsonStore.Read<ThemeDto>(payload);

        if (stored is null)
            return Result.Fail(new Error("snapshot.payload", "The snapshot could not be read."));

        var light = ThemeBuilder.Palette(stored.Light);
        if (light.IsFailure) return light;

        ThemePalette? dark = null;
        if (stored.Dark is not null)
        {
            var parsed = ThemeBuilder.Palette(stored.Dark);
            if (parsed.IsFailure) return parsed;
            dark = parsed.Value;
        }

        var heading = ThemeBuilder.Font(stored.Heading);
        if (heading.IsFailure) return heading;

        var body = ThemeBuilder.Font(stored.Body);
        if (body.IsFailure) return body;

        var typeScale = TypeScale.Create(stored.TypeScale);
        if (typeScale.IsFailure) return typeScale;

        var spacing = SpacingScale.Create(stored.Spacing);
        if (spacing.IsFailure) return spacing;

        var radius = RadiusScale.Create(stored.Radius);
        if (radius.IsFailure) return radius;

        var motion = ThemeBuilder.Motion(stored.Motion);
        if (motion.IsFailure) return motion;

        var scheme = ThemeBuilder.Scheme(stored.DefaultScheme);
        if (scheme.IsFailure) return scheme;

        var fill = ThemeBuilder.Fill(stored.PrimaryFill);
        if (fill.IsFailure) return fill;

        // Everything is parsed before anything is applied. A payload that fails halfway would
        // otherwise leave the theme wearing half of an old design and half of a newer one, which
        // is a state neither version ever had and nobody asked for.
        var renamed = profile.Rename(stored.Name);
        if (renamed.IsFailure) return renamed;

        var palettes = profile.UpdateColours(light.Value, dark, scheme.Value, fill.Value, _clock);
        if (palettes.IsFailure) return palettes;

        var typography = profile.UpdateTypography(heading.Value, body.Value, typeScale.Value, _clock);
        if (typography.IsFailure) return typography;

        var scales = profile.UpdateScales(spacing.Value, radius.Value, _clock);
        if (scales.IsFailure) return scales;

        return profile.UpdateMotion(motion.Value, _clock);
    }
}
