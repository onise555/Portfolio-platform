namespace Folio.Application.Contracts;

// What the owner has already written in another language, read back (SPEC 19). Each mirrors
// the request that writes it, so the admin can show a translation, edit it and send it again
// without reading the public site to find out what is there.

/// <summary>A piece in another language: its title and summary.</summary>
public sealed record WorkTranslationDto(string Language, string Title, string Summary,
    // The case study's blocks in this language, or null when only the title and summary are
    // translated and the piece's own blocks are what a reader of this language sees.
    IReadOnlyList<BlockDto>? Blocks = null);

/// <summary>The profile in another language; section titles are keyed by section key, faces by slug.</summary>
public sealed record ProfileTranslationDto(
    string Language, string? Headline, string? Bio, string? AvailabilityNote,
    IReadOnlyDictionary<string, string> SectionTitles,
    IReadOnlyDictionary<string, FaceTranslationDto>? Faces = null,
    string? ResponseTime = null,
    // Where the owner is, in this language ("თბილისი, საქართველო"); empty reads the profile's own.
    string? Location = null);

/// <summary>A face's headline and bio in one language; either may be left to the original.</summary>
public sealed record FaceTranslationDto(string? Headline, string? Bio);

/// <summary>An owner page in another language, title and blocks together.</summary>
public sealed record PageTranslationDto(string Language, string Title, IReadOnlyList<BlockDto> Blocks);

/// <summary>A throughline in another language: its title and claim.</summary>
public sealed record ThreadTranslationDto(string Language, string Title, string Claim);
