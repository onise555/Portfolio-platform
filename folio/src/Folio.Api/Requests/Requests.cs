using Folio.Application.Contracts;
using Folio.Application.Presentation;

namespace Folio.Api.Requests;

// Users
public sealed record RegisterUserRequest(string Email, string DisplayName, string Password, string Role = "Owner");
public sealed record SignInRequest(string Email, string Password, bool RememberMe = false);
public sealed record SetPasswordRequest(string NewPassword, string? CurrentPassword = null, Guid? UserId = null);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);
public sealed record UpdateShareLinkRequest(
    string Label, DateTimeOffset ExpiresAt, IReadOnlyList<Guid>? HighlightedWorkItems,
    string? IntroMessage, string Lens = "None");
public sealed record UpdateUserRequest(string DisplayName, string Role);
public sealed record SuspendUserRequest(string? Reason);

// Portfolios
public sealed record CreatePortfolioRequest(string Slug, string FullName, string? Headline, string Email);
public sealed record UpdateProfileRequest(
    string FullName, string? Headline, string? Bio, Guid? AvatarId, string? Location,
    string Availability = "OpenToWork", string? AvailabilityNote = null);
public sealed record UpdateContactRequest(
    string Email, string? Phone, string? BookingUrl, IReadOnlyList<SocialLinkDto>? Socials);
public sealed record ChangeSlugRequest(string Slug);
public sealed record SectionsRequest(IReadOnlyList<SectionDto> Sections);
public sealed record ShowcaseRequest(IReadOnlyList<Guid> WorkItemIds);
public sealed record ExperienceRequest(IReadOnlyList<ExperienceDto> Entries);
public sealed record EducationRequest(IReadOnlyList<EducationDto> Entries);
public sealed record CertificatesRequest(IReadOnlyList<CertificateDto> Entries);
public sealed record LanguagesRequest(IReadOnlyList<LanguageDto> Entries);
public sealed record SkillsRequest(IReadOnlyList<SkillDto> Entries);
public sealed record FeedbackPolicyRequest(
    bool AcceptsFeedback, bool RequiresApproval, bool AllowsAnonymous, bool RequiresRating);
public sealed record SetThemeRequest(Guid? ThemeId);

// Work items
public sealed record CreateSoftwareProjectRequest(
    string Title, string Summary, string Slug, DateOnly Start, DateOnly? End,
    string? RepositoryUrl, string? LiveUrl, IReadOnlyList<Guid>? TechnologyIds);
public sealed record CreateMediaProductionRequest(
    string Title, string Summary, string Slug, DateOnly Start, DateOnly? End,
    Guid VideoId, int DurationSeconds, string Role, string? Client, IReadOnlyList<Guid>? ToolIds);
public sealed record CreateDesignWorkRequest(
    string Title, string Summary, string Slug, DateOnly Start, DateOnly? End,
    string Discipline, IReadOnlyList<Guid>? GalleryIds, string? Client, IReadOnlyList<Guid>? ToolIds);
public sealed record UpdateWorkBasicsRequest(string Title, string Summary, DateOnly Start, DateOnly? End);
public sealed record UpdateSoftwareRequest(string? RepositoryUrl, string? LiveUrl, IReadOnlyList<Guid>? TechnologyIds);
public sealed record UpdateMediaRequest(
    Guid VideoId, int DurationSeconds, string Role, string? Client, IReadOnlyList<Guid>? ToolIds);
public sealed record UpdateDesignRequest(
    string Discipline, IReadOnlyList<Guid>? GalleryIds, string? Client, IReadOnlyList<Guid>? ToolIds);
public sealed record SeoRequest(string? MetaTitle, string? MetaDescription);
public sealed record SetCoverRequest(Guid MediaId);
public sealed record ReplaceBlocksRequest(IReadOnlyList<BlockDto> Blocks);
public sealed record TagsRequest(IReadOnlyList<Guid> TagIds);
public sealed record AppendBlockRequest(BlockDto Block);
public sealed record SetLayoutRequest(LayoutSpecDto? Layout);

// Feedback
public sealed record SubmitFeedbackRequest(
    Guid? WorkItemId, string Kind, string? AuthorName, string? AuthorEmail,
    string? AuthorContext, int? Rating, string Body);
public sealed record ImportTestimonialRequest(
    Guid? WorkItemId, string? AuthorName, string? AuthorContext, int? Rating,
    string Body, DateTimeOffset? OriginalDate);
public sealed record ModerateFeedbackRequest(bool Approve, string? RejectionReason);
public sealed record WithdrawFeedbackRequest(string Reason);
public sealed record ReplyRequest(string Text);

// Sharing
public sealed record CreateShareLinkRequest(
    string Label, DateTimeOffset ExpiresAt, IReadOnlyList<Guid>? HighlightedWorkItems,
    string? IntroMessage, string Lens = "None");

// Media
public sealed record CreateMediaRequest(string Kind, string StorageKey, string? AltText, int? Width, int? Height);
public sealed record UpdateMediaAssetRequest(string? AltText, int? Width, int? Height);

// Taxonomy
public sealed record TaxonomyRequest(string Name, string Category);
public sealed record TagRequest(string Name, string? Slug);

// Themes
public sealed record CreateThemeRequest(string Name, ThemePayload Theme);
public sealed record UpdateThemeRequest(string Name, ThemePayload Theme);
