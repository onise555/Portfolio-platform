namespace Folio.Application.Contracts;

public sealed record PaletteDto(
    string Background, string Surface, string Text, string MutedText, string Accent, string Border);

public sealed record FontDto(string Name, string Fallback);

public sealed record MotionTokensDto(int SmallMs, int MediumMs, int LargeMs, string Easing, string Intensity);

public sealed record ThemeDto(
    Guid Id, Guid PortfolioId, string Name,
    PaletteDto Light, PaletteDto? Dark,
    FontDto Heading, FontDto Body,
    IReadOnlyList<int> TypeScale, IReadOnlyList<int> Spacing, IReadOnlyList<int> Radius,
    MotionTokensDto Motion,
    // Defaulted so a snapshot written before the theme had them reads as what it was then.
    string DefaultScheme = "Light", string PrimaryFill = "Ink");
