namespace Folio.Application.Contracts;

public sealed record CvProjectDto(
    string Title, string Summary, string? Link, IReadOnlyList<string> Technologies, string Period);

public sealed record CvDto(
    string Lens, string FullName, string? Headline, string? Location, string Availability,
    string Email, string? Phone, IReadOnlyList<SocialLinkDto> Links,
    string? Summary,
    IReadOnlyList<string> Skills,
    IReadOnlyList<CvProjectDto> Projects,
    IReadOnlyList<ExperienceDto> Experience,
    IReadOnlyList<EducationDto> Education,
    IReadOnlyList<CertificateDto> Certificates,
    IReadOnlyList<LanguageDto> Languages);
