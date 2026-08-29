using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Presentation;
using Folio.TestKit;
using Folio.TestKit.Fixtures;

namespace Folio.Domain.Tests;

public static class ThemeTests
{
    public static PresentationProfile BuildNoir(PortfolioId portfolioId)
    {
        var white = Color.FromHex("#FFFFFF").Value;
        var light = ThemePalette.Create(white, white,
            Color.FromHex("#1A1A1A").Value, Color.FromHex("#949494").Value,
            Color.FromHex("#949494").Value, Color.FromHex("#E2E2E2").Value).Value;

        return PresentationProfile.Create(portfolioId, "Noir", light, null,
            FontFamily.Create("Space Grotesk", FontFallback.Sans).Value,
            FontFamily.Create("Inter", FontFallback.Sans).Value,
            TypeScale.Create(new[] { 13, 16, 20, 25, 31, 39 }).Value,
            SpacingScale.Create(new[] { 4, 8, 16, 24, 40, 64 }).Value,
            RadiusScale.Create(new[] { 0, 6, 12, 24 }).Value,
            MotionTokens.Create(MotionFixtures.Ms(150), MotionFixtures.Ms(300), MotionFixtures.Ms(500),
                Easing.Standard, MotionIntensity.Standard).Value).Value;
    }

    public static void Run()
    {
        Check.Section("Presentation / Theme system");

        Check.Fails(FontFamily.Create("  ", FontFallback.Sans), "font.name", "blank font name rejected");
        Check.Fails(TypeScale.Create(new[] { 12, 14 }), "typescale.count", "2-step type scale rejected");
        Check.Fails(TypeScale.Create(new[] { 12, 14, 14, 18, 24 }), "typescale.order", "non-increasing type scale rejected");
        Check.Fails(SpacingScale.Create(new[] { 4, 8, 6, 16 }), "spacing.order", "non-increasing spacing rejected");

        var white = Color.FromHex("#FFFFFF").Value;
        var offWhite = Color.FromHex("#F0F0F0").Value;
        var ink = Color.FromHex("#1A1A1A").Value;
        var gray767676 = Color.FromHex("#767676").Value;
        var muted949494 = Color.FromHex("#949494").Value;
        var mutedTooLight = Color.FromHex("#A0A0A0").Value;
        var border = Color.FromHex("#E2E2E2").Value;

        Check.Fails(ThemePalette.Create(white, offWhite, gray767676, muted949494, muted949494, border),
            "palette.surface_contrast", "text passing bg but failing surface rejected");
        Check.Fails(ThemePalette.Create(white, white, ink, mutedTooLight, muted949494, border),
            "palette.muted_contrast", "too-light muted text rejected");
        Check.Ok(ThemePalette.Create(white, white, ink, muted949494, muted949494, border), "valid palette accepted");

        Check.Fails(MotionTokens.Create(MotionFixtures.Ms(300), MotionFixtures.Ms(200), MotionFixtures.Ms(500),
                Easing.Standard, MotionIntensity.Standard),
            "motiontokens.order", "unordered motion durations rejected");

        var clock = new FixedClock();
        var theme = BuildNoir(PortfolioId.New());
        Check.Ok(theme.UpdateMotion(
                MotionTokens.Create(MotionFixtures.Ms(120), MotionFixtures.Ms(240), MotionFixtures.Ms(420),
                    Easing.Emphasized, MotionIntensity.Expressive).Value, clock),
            "motion tokens updated");
        Check.True(theme.DomainEvents.Any(e => e is PresentationProfileChanged),
            "theme update raised PresentationProfileChanged");
    }
}
