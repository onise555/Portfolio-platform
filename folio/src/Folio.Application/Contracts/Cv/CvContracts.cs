namespace Folio.Application.Contracts;

/// <summary>
/// <paramref name="Client"/> is who the work was for. FIELD-REFERENCE places it on the case-study
/// head <em>and</em> in the CV, and it reached neither: both <c>DesignFacet</c> and
/// <c>FilmFacet</c> carry a client, and no CV ever read one. For commissioned work that is the
/// line a reader looks for first, and a designer's CV that cannot name a client is a CV with the
/// interesting column missing.
/// </summary>
public sealed record CvProjectDto(
    string Title, string Summary, string? Link, IReadOnlyList<string> Technologies, string Period,
    string? Client = null,
    // Which practice the piece is filed under. FIELD-REFERENCE puts disciplines in the list, in
    // the filter and in the CV; the first two were built and this one was not, so a CV that
    // deliberately mixes three disciplines could not say which was which - and separating them is
    // the entire argument this portfolio makes.
    IReadOnlyList<string>? Disciplines = null);

public sealed record CvDto(
    string Lens, string FullName, string? Headline, string? Location, string Availability,
    string Email, string? Phone, IReadOnlyList<SocialLinkDto> Links,
    string? Summary,
    IReadOnlyList<string> Skills,
    IReadOnlyList<CvProjectDto> Projects,
    IReadOnlyList<ExperienceDto> Experience,
    IReadOnlyList<EducationDto> Education,
    IReadOnlyList<CertificateDto> Certificates,
    IReadOnlyList<LanguageDto> Languages,
    // The language the CV is written in - SPEC 19 asks for one per language, and this is how
    // the print view knows which it was handed.
    string? Language = null,
    // The parts, in the order the owner prints them for this lens; a part the owner switched
    // off is absent here and empty above, so the print view reads this and nothing else.
    IReadOnlyList<string>? Sections = null,
    // Awards the pieces on this CV received, newest first - a line a CV reader looks for and
    // the pages already showed.
    IReadOnlyList<CvAwardDto>? Awards = null);

/// <summary><paramref name="WorkTitle"/> is null for the owner's own awards, which name no piece.</summary>
public sealed record CvAwardDto(string Title, string Issuer, DateOnly ReceivedOn, string? WorkTitle);
