using Folio.Application.Contracts;
using Folio.Application.Presentation;

namespace Folio.Api.Requests;

// Users
public sealed record RegisterUserRequest(string Email, string DisplayName, string Password, string Role = "Owner");

/// <summary>docs/ROLES.md: the account to let help, by the email it signs in with.</summary>
public sealed record CollaboratorRequest(string Email);
/// <summary>
/// <paramref name="Code"/> is the six digits from the authenticator, sent with the credentials
/// rather than in a second round trip. An account without two-factor ignores it; one with it
/// refuses the sign-in as <c>auth.two_factor_required</c> until it arrives, which is the signal
/// a client shows the field on.
/// </summary>
public sealed record SignInRequest(
    string Email, string Password, bool RememberMe = false, string? Code = null);
public sealed record SetPasswordRequest(string NewPassword, string? CurrentPassword = null, Guid? UserId = null);
public sealed record ForgotPasswordRequest(string Email);
public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);
public sealed record UpdateShareLinkRequest(
    string Label, DateTimeOffset ExpiresAt, IReadOnlyList<Guid>? HighlightedWorkItems,
    string? IntroMessage, string Lens = "None",
    string? Headline = null, string? Bio = null, string? PrivateNote = null);
public sealed record UpdateUserRequest(string DisplayName, string Role);
public sealed record SuspendUserRequest(string? Reason);

// Portfolios
public sealed record CreatePortfolioRequest(string Slug, string FullName, string? Headline, string Email);
public sealed record UpdateProfileRequest(
    string FullName, string? Headline, string? Bio, Guid? AvatarId, string? Location,
    string Availability = "OpenToWork", string? AvailabilityNote = null, string? ResponseTime = null);
public sealed record UpdateContactRequest(
    string Email, string? Phone, string? BookingUrl, IReadOnlyList<SocialLinkDto>? Socials);
public sealed record ChangeSlugRequest(string Slug);
public sealed record SectionsRequest(IReadOnlyList<SectionDto> Sections);
public sealed record ShowcaseRequest(IReadOnlyList<Guid>? WorkItemIds);
public sealed record ExperienceRequest(IReadOnlyList<ExperienceDto> Entries);
public sealed record EducationRequest(IReadOnlyList<EducationDto> Entries);
public sealed record CertificatesRequest(IReadOnlyList<CertificateDto> Entries);
public sealed record LanguagesRequest(IReadOnlyList<LanguageDto> Entries);
public sealed record ProfessionsRequest(IReadOnlyList<ProfessionDto> Entries);
public sealed record SkillsRequest(IReadOnlyList<SkillDto> Entries);
public sealed record FeedbackPolicyRequest(
    bool AcceptsFeedback, bool RequiresApproval, bool AllowsAnonymous, bool RequiresRating);
/// <summary>One lens's CV: the headline for this reader, the parts in print order, the pieces put forward.</summary>
public sealed record CvLensSettingsRequest(
    string? Headline, IReadOnlyList<CvSectionSettingDto>? Sections, IReadOnlyList<Guid>? Projects,
    bool AttachPdfToFirstAnswer);
public sealed record SetThemeRequest(Guid? ThemeId);
public sealed record SetLocaleRequest(string Locale);

// Work items
public sealed record UpdateWorkBasicsRequest(string Title, string Summary, DateOnly Start, DateOnly? End);
public sealed record SeoRequest(string? MetaTitle, string? MetaDescription, Guid? OgImageId = null);
public sealed record RepositoryDraftRequest(string RepositoryUrl);
public sealed record InterviewPrepRequest(string JobText, string? Label = null, bool Create = true, int? Days = null);
public sealed record ConfirmRepositoryDraftRequest(RepositoryDraftDto Draft, IReadOnlyList<Guid>? DisciplineIds);
public sealed record CreateWorkItemRequest(
    string Title, string Summary, string Slug, DateOnly Start, DateOnly? End,
    IReadOnlyList<Guid>? DisciplineIds);

public sealed record SetDisciplinesRequest(IReadOnlyList<Guid>? DisciplineIds);

public sealed record SetCoverRequest(Guid MediaId);
public sealed record ReplaceBlocksRequest(IReadOnlyList<BlockDto>? Blocks);
public sealed record TagsRequest(IReadOnlyList<Guid>? TagIds);
public sealed record AppendBlockRequest(BlockDto Block);
public sealed record SetLayoutRequest(LayoutSpecDto? Layout);
public sealed record ScheduleRequest(DateTimeOffset At);

// Feedback
public sealed record SubmitFeedbackRequest(
    Guid? WorkItemId, string Kind, string? AuthorName, string? AuthorEmail,
    string? AuthorContext, int? Rating, string Body,
    bool ConsentsToPublication = false,
    // SPEC 7.3's guard fields; see IFormGuarded.
    string? Website = null, DateTimeOffset? FormOpenedAt = null, string? TurnstileToken = null,
    // The Contact form's "What is it about?": one of the owner's faces by slug, or none.
    string? Face = null)
    : Folio.Api.Infrastructure.IFormGuarded;
public sealed record ImportTestimonialRequest(
    Guid? WorkItemId, string? AuthorName, string? AuthorContext, int? Rating,
    string Body, DateTimeOffset? OriginalDate);
public sealed record ModerateFeedbackRequest(bool Approve, string? RejectionReason);
public sealed record WithdrawFeedbackRequest(string Reason);
public sealed record ReplyRequest(string Text);

// Sharing
/// <summary>
/// <c>DisciplineIds</c> and <c>TagIds</c>, spelled the way every other request and every DTO in
/// this API spells them. They were <c>Disciplines</c> and <c>Tags</c> here alone, and the cost of
/// that was specific: a client following the convention it had learned everywhere else sent
/// <c>disciplineIds</c>, System.Text.Json ignored the member it did not know, and the API answered
/// 201 with an <b>unfiltered</b> link. On the one endpoint whose entire job is narrowing what a
/// stranger is shown, the failure was silent and in the direction of showing more.
/// </summary>
public sealed record CreateShareLinkRequest(
    string Label, DateTimeOffset ExpiresAt, IReadOnlyList<Guid>? HighlightedWorkItems,
    string? IntroMessage, string Lens = "None",
    bool IncludesDrafts = false, Guid? ScopedTo = null, Guid? Focus = null,
    string? PrivateNote = null,
    IReadOnlyList<Guid>? DisciplineIds = null,
    IReadOnlyList<string>? Facets = null,
    IReadOnlyList<Guid>? TagIds = null,
    string? Headline = null,
    string? Bio = null);

// Media
public sealed record CreateMediaRequest(
    string Kind, string StorageKey, string? AltText, int? Width, int? Height,
    int? DurationMs = null, decimal? FocalX = null, decimal? FocalY = null,
    string? Placeholder = null, long? Bytes = null, string? ContentType = null);
public sealed record UpdateMediaAssetRequest(string? AltText, int? Width, int? Height);

// Taxonomy
public sealed record DisciplineRequest(string Name, string Slug, int Order);

public sealed record DisciplineOrderRequest(IReadOnlyList<Guid>? Ids);
/// <summary>Every entry of one kind exactly once, in the order they should appear.</summary>
public sealed record TaxonomyOrderRequest(IReadOnlyList<Guid>? Ids);

public sealed record MergeTaxonomyRequest(Guid IntoId);

public sealed record SiteSettingsRequest(
    string SiteName, string? DefaultMetaTitle, string? DefaultMetaDescription,
    Guid? DefaultOgImageId, Guid? FaviconId,
    string? Robots, bool IndexingEnabled, string? CanonicalHost, string? TimeZone,
    bool? AssistantEnabled = null);

public sealed record PageRequest(
    string Kind, string Slug, string Title, bool ShowInFooter, int Order, bool ShowInHeader = false);

/// <summary>
/// <c>OgImageId</c> is the page's social image. The command always took it; the request did
/// not, so the endpoint passed null and every save of a page's title cleared its image.
/// </summary>
public sealed record UpdatePageRequest(
    string Title, string Slug, int Order, bool ShowInFooter, string? MetaTitle, string? MetaDescription,
    bool ShowInHeader = false, Guid? OgImageId = null);

public sealed record PageBlocksRequest(IReadOnlyList<Folio.Application.Contracts.BlockDto>? Blocks);

public sealed record RedirectRequest(string FromPath, string ToPath, int StatusCode);

public sealed record SpecPresetRequest(string Name, string Kind, string Spec);

/// <summary>Which section of the preset's own portfolio receives it, by key.</summary>
public sealed record ApplyPresetRequest(Guid PresetId);

public sealed record MediaCollectionRequest(string Name, string Kind, Guid? WorkItemId);

public sealed record CollectionItemsRequest(IReadOnlyList<Guid>? MediaIds);

public sealed record TwoFactorRequest(string Secret, string? Code = null);

/// <summary>What proves it is still the owner: the current password, or an authenticator or recovery code.</summary>
public sealed record TwoFactorConfirmationRequest(string? Password = null, string? Code = null);

public sealed record UpdateMyAccountRequest(string DisplayName);

public sealed record ChangeEmailRequest(string Email, string Password);

/// <summary>The token from the confirmation link, exactly as the link carried it.</summary>
public sealed record ConfirmEmailRequest(string Token);

public sealed record LabelRequest(string? Label);

public sealed record AnswerFeedbackRequest(string Body);

public sealed record TestNotificationRequest(string Channel);

public sealed record PortfolioSeoRequest(string? MetaTitle, string? MetaDescription, Guid? OgImageId = null);

public sealed record AwardsRequest(IReadOnlyList<Folio.Application.Contracts.AwardDto>? Awards);

public sealed record MediaFramingRequest(decimal? FocalX, decimal? FocalY, string? Placeholder);
/// <summary>The still shown before a video plays; null clears it.</summary>
public sealed record MediaPosterRequest(Guid? PosterId);
/// <summary>A chunked upload: the file's name and size, and the part size to cut it at (256 KB to 8 MB; 8 MB when absent).</summary>
public sealed record BeginMediaUploadRequest(string? FileName, long TotalBytes, int? PartBytes = null);
public sealed record CompleteMediaUploadRequest(string? AltText);

public sealed record MediaLibraryDetailsRequest(
    string? Title, string? OriginalFileName, string? Checksum, string? License, string? Attribution);

public sealed record MediaRenditionRequest(
    long? Bytes, string? ContentType, int? DurationMs,
    IReadOnlyList<Folio.Application.Contracts.MediaVariantDto>? Variants);

public sealed record ThreadRequest(
    string Slug, string Title, string Claim, int Order,
    IReadOnlyList<Folio.Application.Contracts.ThreadEvidenceDto>? Evidence);

public sealed record TaxonomyRequest(string? Name, string? Slug, string? Category, int? Order = null);
public sealed record TagRequest(string Name, string? Slug, int? Order = null);

// Themes
public sealed record CreateThemeRequest(string Name, ThemePayload Theme);
public sealed record UpdateThemeRequest(string Name, ThemePayload Theme);

public sealed record StartConversationRequest(string PortfolioSlug, string SessionKey);

public sealed record ConversationMessageRequest(string SessionKey, string Text);

public sealed record ConversationActionRequest(string SessionKey);

/// <summary>The visitor's message for the owner, and - if they chose to give one - a name and an address to be reached at.</summary>
public sealed record HandoffRequest(string SessionKey, string Message, string? Name = null, string? Email = null);

public sealed record TranslationRequest(string Title, string Summary);

/// <summary>SPEC 19. Every field optional but one has to be given; section titles are keyed by section key.</summary>
public sealed record ProfileTranslationRequest(
    string? Headline, string? Bio, string? AvailabilityNote, Dictionary<string, string>? SectionTitles,
    Dictionary<string, Folio.Application.Contracts.FaceTranslationDto>? Faces = null,
    string? ResponseTime = null, string? Location = null);

public sealed record PageTranslationRequest(string Title, IReadOnlyList<Folio.Application.Contracts.BlockDto>? Blocks);

public sealed record ThreadTranslationRequest(string Title, string Claim);

public sealed record NotificationPreferenceRequest(
    IReadOnlyList<string>? Channels, string? QuietFrom, string? QuietTo, string? MinimumUrgency);

public sealed record TelegramRequest(string ChatId);

public sealed record PhoneNumberRequest(string PhoneNumber);

/// <summary>The three fields of a browser's <c>PushSubscription.toJSON()</c>: the endpoint, and <c>keys.p256dh</c> and <c>keys.auth</c>.</summary>
public sealed record PushSubscriptionRequest(string Endpoint, string P256dh, string Auth);

public sealed record PasskeyRegistrationRequest(Guid Handle, string ResponseJson, string? Name);

public sealed record PasskeyAssertionRequest(Guid Handle, string ResponseJson);

public sealed record RenamePasskeyRequest(string? Name);

public sealed record CvRequestRequest(
    string Email, string? Name, string? Context,
    string? Website = null, DateTimeOffset? FormOpenedAt = null, string? TurnstileToken = null)
    : Folio.Api.Infrastructure.IFormGuarded;
public sealed record ConfirmCvImportRequest(
    CvImportDraftDto Draft, bool Profile = true, bool Experience = true, bool Education = true, bool Skills = true);

public sealed record SuppressionRequest(string Address, string? Reason, string? Detail);

public sealed record PresentationRequest(string? WebsiteUrl, string? Icon, Guid? MarkId = null);

public sealed record UserPreferencesRequest(string? TimeZone, string? Locale, Guid? AvatarId);

// Visits
/// <summary>
/// One batch from the browser. Read the parameter list as the contract SPEC 4.1 makes: a random
/// session id the tab made up, a start time, a device class, a viewport width (bucketed on the
/// server), what was read and what was done. There is no field for an address, a fingerprint or a
/// user agent, and the unknown-member rule refuses a body that tries to send one. The country and
/// the referrer are read from headers the edge sets, never from the body.
/// </summary>
public sealed record VisitBatchRequest(
    string SessionId, DateTimeOffset StartedAt, string Device, int ViewportWidth,
    IReadOnlyList<PageVisitDto>? Pages, IReadOnlyList<InteractionEventDto>? Events,
    string? Connection = null, bool Returning = false,
    string? UtmSource = null, string? UtmMedium = null, string? UtmCampaign = null);
