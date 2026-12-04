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

        SchemeAndButton();
    }

    /// <summary>The palette a reader first sees, and what fills the primary button.</summary>
    private static void SchemeAndButton()
    {
        Check.Section("Presentation / Theme scheme and primary button");
        var clock = new FixedClock();
        var noir = BuildNoir(PortfolioId.New());
        Check.True(noir.DefaultScheme == ColorScheme.Light && noir.PrimaryFill == ButtonFill.Ink,
            "a theme made without them opens light with the ink button");

        var white = Color.FromHex("#FFFFFF").Value;
        var ink = Color.FromHex("#1A1A1A").Value;
        var muted = Color.FromHex("#949494").Value;
        var border = Color.FromHex("#E2E2E2").Value;
        var night = ThemePalette.Create(Color.FromHex("#0B0B0C").Value, Color.FromHex("#141516").Value,
            Color.FromHex("#F2F2EE").Value, Color.FromHex("#B4B8AE").Value, Color.FromHex("#C6F432").Value,
            Color.FromHex("#2C2E30").Value).Value;

        Check.Fails(noir.UpdateColours(noir.Light, null, ColorScheme.Dark, ButtonFill.Ink, clock),
            "theme.scheme_palette", "opening dark with no dark palette refused");
        Check.Fails(noir.UpdateColours(noir.Light, null, ColorScheme.System, ButtonFill.Ink, clock),
            "theme.scheme_palette", "following the device with no dark palette refused");
        Check.Ok(noir.UpdateColours(noir.Light, night, ColorScheme.Dark, ButtonFill.Accent, clock),
            "opening dark with a dark palette and an accent button accepted");
        Check.True(noir.DefaultScheme == ColorScheme.Dark && noir.PrimaryFill == ButtonFill.Accent && noir.Dark == night,
            "the scheme, the button and the palette are all kept");

        // Dropping the night while still opening dark would open into nothing; dropping it and
        // opening light in the same step is the edit the owner meant.
        Check.Fails(noir.UpdateColours(noir.Light, null, ColorScheme.Dark, ButtonFill.Accent, clock), "theme.scheme_palette",
            "dropping the night of a theme that opens dark refused");
        Check.Ok(noir.UpdateColours(noir.Light, null, ColorScheme.Light, ButtonFill.Ink, clock),
            "dropping the night and opening light in one step accepted");

        // #777777 sits in the band where neither near-black (4.37:1) nor white (4.48:1) reaches 4.5:1,
        // and still clears the 3:1 an accent owes a white page.
        var grey = ThemePalette.Create(white, white, ink, muted, Color.FromHex("#777777").Value, border).Value;
        Check.True(grey.AccentLabelContrast < 4.5, "a mid-grey accent carries no label at 4.5:1");
        Check.Fails(noir.UpdateColours(grey, null, ColorScheme.Light, ButtonFill.Accent, clock),
            "theme.button_contrast", "an accent button nothing reads on refused");
        Check.Ok(noir.UpdateColours(grey, null, ColorScheme.Light, ButtonFill.Ink, clock),
            "the same accent with the ink button accepted");
        Check.True(night.AccentLabelContrast >= 4.5, "lime carries near-black at 4.5:1 or more");
        Check.Fails(PresentationProfile.Create(PortfolioId.New(), "Grey", grey, null,
                noir.Heading, noir.Body, noir.TypeScale, noir.Spacing, noir.Radius, noir.Motion,
                ColorScheme.Light, ButtonFill.Accent),
            "theme.button_contrast", "a new theme is held to the same rule");
    }
}
