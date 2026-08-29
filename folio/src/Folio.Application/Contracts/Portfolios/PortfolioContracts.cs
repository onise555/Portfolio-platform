namespace Folio.Application.Contracts;

// A module's DTOs form one contract surface and version together, so they share a file
// (documented exception to the one-type-per-file rule).

public sealed record SocialLinkDto(string Kind, string? Label, string Url);

public sealed record ContactDto(string Email, string? Phone, string? BookingUrl, IReadOnlyList<SocialLinkDto> Socials);

/// <summary>
/// A section plus its optional composition. Omitting Layout/Motion/Style keeps whatever the
/// section already had — so reordering sections in a simple UI never silently discards design
/// work done in the composition editor.
/// </summary>
public sealed record SectionDto(
    string Kind, int Order, bool IsVisible, string? Title, string Filter,
    LayoutSpecDto? Layout = null, MotionSpecDto? Motion = null, StyleSpecDto? Style = null);

public sealed record SkillDto(Guid TechnologyId, string? TechnologyName, string Tier, string? Level, string? Note);

public sealed record LanguageDto(string Name, string Proficiency);

public sealed record CertificateDto(string Title, string Issuer, DateOnly IssuedOn, string? CredentialUrl, Guid? ImageId);

public sealed record ExperienceDto(
    string Role, string Company, DateOnly Start, DateOnly? End, string Type,
    string? Summary, IReadOnlyList<string> Highlights, string? CompanyUrl);

public sealed record EducationDto(string Institution, string Program, DateOnly Start, DateOnly? End, string? Description);

public sealed record FeedbackPolicyDto(bool AcceptsFeedback, bool RequiresApproval, bool AllowsAnonymous, bool RequiresRating);

/// <summary>What a visitor may see: published portfolios only, no owner or draft metadata.</summary>
public sealed record PortfolioPublicDto(
    Guid Id, string Slug, string FullName, string? Headline, string? Bio, string? Location,
    Guid? AvatarId, string Availability, string? AvailabilityNote, Guid? ThemeId,
    ContactDto Contact,
    IReadOnlyList<SectionDto> Sections,
    IReadOnlyList<Guid> Showcase,
    IReadOnlyList<SkillDto> Skills,
    IReadOnlyList<LanguageDto> Languages,
    IReadOnlyList<CertificateDto> Certificates,
    IReadOnlyList<ExperienceDto> Experience,
    IReadOnlyList<EducationDto> Education);

/// <summary>The owner's view: adds state, ownership and the feedback policy.</summary>
public sealed record PortfolioAdminDto(
    PortfolioPublicDto Content, Guid OwnerId, string State,
    DateTimeOffset? PublishedAt, FeedbackPolicyDto FeedbackPolicy);

public sealed record PortfolioSummaryDto(Guid Id, string Slug, string FullName, string? Headline, string State);
