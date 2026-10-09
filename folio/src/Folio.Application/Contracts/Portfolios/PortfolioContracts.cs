using Folio.Domain.Portfolios;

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
/// <summary>
/// A filter over three dimensions. Terms within one are alternatives; the dimensions narrow each
/// other. Everything omitted means "do not narrow on this", so an empty filter is everything.
/// </summary>
public sealed record WorkFilterDto(
    IReadOnlyList<string>? Facets = null,
    IReadOnlyList<Guid>? DisciplineIds = null,
    IReadOnlyList<Guid>? TagIds = null);

/// <summary>
/// <c>Key</c> is what allows three Work sections on one page - Engineering, Games, Film - each
/// with its own filter and title. Kind alone allowed exactly one of each, which is the shape a
/// single-discipline portfolio has.
///
/// <para><c>Lens</c> is who that section is for. Null, or an empty <c>VisibleTo</c>, is everyone -
/// which is what almost every section is, and what every section unavoidably was, because until
/// this field existed no request the API accepted could put a lens on one. <c>IsVisible</c> is the
/// neighbouring switch and means something else: the owner turning a section off for everybody,
/// rather than choosing who it is on for.</para>
/// </summary>
public sealed record SectionDto(
    string Kind, string Key, int Order, bool IsVisible, string? Title, WorkFilterDto? Filter = null,
    LayoutSpecDto? Layout = null, MotionSpecDto? Motion = null, StyleSpecDto? Style = null,
    LensSpecDto? Lens = null,
    // How the section's cards are drawn - shell, aspect, slots, card motion. Null is the
    // section kind's own card.
    CardSpecDto? Card = null,
    // The faces (profession slugs) it is shown on; empty is every face. Omitted on a write, the
    // section keeps the faces it had.
    IReadOnlyList<string>? Faces = null);

/// <summary>
/// A skill, and the practices it was proved in. Without the attribution "C#" appears once and
/// reads as backend, though the same language runs the Unity game - which is how a reader files
/// a whole portfolio under whichever discipline they happened to see first.
/// </summary>
public sealed record SkillDto(
    Guid TechnologyId, string? TechnologyName, string Tier, string? Level, string? Note,
    IReadOnlyList<Guid>? DisciplineIds = null, IReadOnlyList<Guid>? Evidence = null,
    // Evidence, resolved: the published work each id names, as a link. Filled on the public read
    // only; the ids are the write shape and stay. A visitor was shown the evidence as five
    // GUIDs under a skill, which proves nothing to anyone.
    IReadOnlyList<WorkRefDto>? EvidenceWork = null);

/// <summary>A piece of work as a link: what a list of work ids resolves to for a visitor.</summary>
public sealed record WorkRefDto(Guid Id, string Title, string Slug);

public sealed record AwardDto(string Title, string Issuer, DateOnly ReceivedOn, string? Note, string? Url);

/// <summary>
/// An award with the work it was given for. <see cref="SectionKind.Awards"/> exists so a page has
/// somewhere to gather them, and until this shape nothing gathered them: awards were on each
/// <c>WorkItemDto</c> and nowhere else, so a section would have needed every case study loaded to
/// show one line. The work's title and slug are here so the line can say "for Signal Loss →".
/// </summary>
public sealed record PortfolioAwardDto(
    string Title, string Issuer, DateOnly ReceivedOn, string? Note, string? Url,
    // The piece it was given for; null for the owner's own awards, which name no piece.
    Guid? WorkItemId, string? WorkTitle, string? WorkSlug);

public sealed record LanguageDto(string Name, string Proficiency);

/// <summary>
/// One way the owner presents themself - see <see cref="Profession"/>. The disciplines are in
/// order, the leading one first. Exactly one is the default when there are any.
/// </summary>
public sealed record ProfessionDto(
    string Slug, string Title, string? Headline, IReadOnlyList<Guid> DisciplineIds, bool IsDefault,
    // What the header's face switch shows when the title does not fit (at most 16 characters).
    string? ShortLabel = null,
    // The audience the face speaks to - Recruiter, Engineer or Client - or null for everybody.
    string? Lens = null,
    // What About says for this face; on the public read, in the language served, falling back to
    // the profile's bio. Null on the owner's read means the face keeps the profile's.
    string? Bio = null);

/// <summary>
/// <c>DisciplineIds</c> on these three is what lets a private link narrow the history the way it
/// already narrowed the work and the skills. Empty means unattributed, not universal - the same
/// reading a skill carries, so a reader meeting several lists on one page holds one rule.
/// </summary>
public sealed record CertificateDto(string Title, string Issuer, DateOnly IssuedOn, string? CredentialUrl,
    Guid? ImageId, IReadOnlyList<Guid>? DisciplineIds = null,
    // The issuer's number for it ("AZ-204"), said beside the issuer.
    string? CredentialId = null);

public sealed record ExperienceDto(
    string Role, string Company, DateOnly Start, DateOnly? End, string Type,
    string? Summary, IReadOnlyList<string> Highlights, string? CompanyUrl,
    IReadOnlyList<Guid>? DisciplineIds = null, Guid? LogoId = null,
    // Where the job was done, and the tools it was done with (registry ids, in order).
    string? Location = null, IReadOnlyList<Guid>? TechnologyIds = null);

public sealed record EducationDto(string Institution, string Program, DateOnly Start, DateOnly? End,
    string? Description, IReadOnlyList<Guid>? DisciplineIds = null, Guid? LogoId = null);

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
    IReadOnlyList<EducationDto> Education,
    // The professions, in the owner's order, one of them default. Empty means the portfolio has
    // one face and shows all of it.
    IReadOnlyList<ProfessionDto> Professions,
    SeoDto Seo,
    // Every asset the ids above point at - the avatar, the certificates' images, the og:image -
    // resolved once. See MediaRefDto.
    IReadOnlyList<MediaRefDto> Media,
    // The language the portfolio is written in, so a renderer can set <html lang> to what is
    // actually on the page. It was "en" by assumption everywhere, which for a Georgian owner
    // was a claim, not a default.
    string DefaultLocale,
    // What the Contact form may ask and must ask: whether feedback is accepted at all, whether
    // a name is needed, whether a rating is. It lived on the owner's DTO only, so a visitor's
    // form could not shape itself and asked the same four things of everybody - FRONTEND-DESIGN
    // §15 had promised a form "shaped by the policy" against a contract that never said it.
    FeedbackPolicyDto? FeedbackPolicy = null,
    // The language this response is in: the default locale, or the translation ?lang= asked
    // for when the profile has one. A renderer sets <html lang> from it, not from a guess.
    string? Language = null,
    // The languages the profile is translated into, for the hreflang alternates and a switch.
    IReadOnlyList<string>? Translations = null,
    // How soon the owner answers, in the language served: the Contact page's "Answers in".
    string? ResponseTime = null);

/// <summary>The owner's view: adds state, ownership, the feedback policy and how each CV is shaped.</summary>
public sealed record PortfolioAdminDto(
    PortfolioPublicDto Content, Guid OwnerId, string State,
    DateTimeOffset? PublishedAt, FeedbackPolicyDto FeedbackPolicy,
    // One CV per lens, as the owner shaped it - defaults filled in, so the admin screen reads
    // the portfolio once and has every tab. The same value GET /cv-settings returns.
    CvSettingsDto? CvSettings = null,
    // The owner's own awards - the ones that name no piece - for the editor; the public
    // Awards route lists them beside the pieces' own.
    IReadOnlyList<AwardDto>? Awards = null,
    // Who helps on the portfolio (docs/ROLES.md), for its owner; null when a collaborator reads
    // it - the others who help are not theirs to see.
    IReadOnlyList<CollaboratorDto>? Collaborators = null);

/// <summary>
/// A skill as the portfolio would write it (GET /portfolios/{id}/skills/suggestion): the pieces
/// whose code names the technology, their practices, a tier and a level the pieces carry, how
/// many pieces there are in all, and the jobs that list it.
/// </summary>
public sealed record SkillSuggestionDto(
    IReadOnlyList<Guid> Evidence, IReadOnlyList<Guid> DisciplineIds, string Tier, string? Level,
    int Pieces, IReadOnlyList<string> Jobs);

/// <summary>Someone who helps on a portfolio: the account, its name and email, since when.</summary>
public sealed record CollaboratorDto(Guid UserId, string DisplayName, string Email, DateTimeOffset AddedAt);

public sealed record PortfolioSummaryDto(Guid Id, string Slug, string FullName, string? Headline, string State,
    // What the reader is to it - "Owner", or "Collaborator" for one they help on (docs/ROLES.md),
    // so the admin offers each only what that role may do.
    string Role = "Owner");
