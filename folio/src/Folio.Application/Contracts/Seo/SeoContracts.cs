namespace Folio.Application.Contracts;

/// <summary>
/// <paramref name="Languages"/> drives the hreflang alternates SPEC 19 asks for. Empty means the
/// page exists only in the primary language, which is the normal case and not a gap.
/// </summary>
/// <summary>
/// <paramref name="PrimaryLanguage"/> is the one alternate that is served at the bare path; every
/// other language is the same page with a <c>?lang=</c> on it. The renderer used to decide that
/// by comparing against the literal "en", so a Georgian page would have been advertised at
/// <c>?lang=ka</c> while the bare URL claimed to be the English one that does not exist.
/// </summary>
public sealed record SiteMapEntryDto(
    string Path, DateTimeOffset? LastModified, string ChangeFrequency, string Priority,
    IReadOnlyList<string>? Languages = null, string PrimaryLanguage = "en");

public sealed record SiteMapDto(IReadOnlyList<SiteMapEntryDto> Entries);

/// <summary>
/// A plain-text digest for AI crawlers and agents (llms.txt). Recruiters increasingly reach a
/// candidate through an assistant, so the site is written to be quotable by one.
/// </summary>
public sealed record LlmsTxtDto(string Content);

/// <summary>
/// One schema.org node. The payload is a loose dictionary on purpose: schema.org is an open
/// vocabulary, the properties differ per type, and a typed record per type would be fifteen
/// records that all mean "a JSON object".
/// </summary>
public sealed record StructuredDataNodeDto(string Type, IReadOnlyDictionary<string, object?> Properties);

public sealed record StructuredDataDto(IReadOnlyList<StructuredDataNodeDto> Nodes);

public sealed record VideoSiteMapEntryDto(
    string Path, string Title, string Description,
    Guid? ThumbnailMediaId, string? ContentUrl, int? DurationSeconds, DateTimeOffset? PublishedAt);

public sealed record VideoSiteMapDto(IReadOnlyList<VideoSiteMapEntryDto> Entries);

public sealed record ConversationTurnDto(
    int Order, string Role, string Text, DateTimeOffset At,
    // What this answer was grounded in; a transcript read later keeps every answer's links.
    IReadOnlyList<string>? Citations = null);

/// <summary>What a tool did when it ran: the sentence the transcript records, and a link when there is one.</summary>
public sealed record ToolOutcomeDto(string Tool, string Summary, string? Url = null, Guid? Id = null);

public sealed record PendingActionDto(
    string Tool, string Arguments, DateTimeOffset RequestedAt, ToolOutcomeDto? Outcome = null);

/// <summary>
/// The session as a caller sees it. The session key is deliberately absent: the caller already
/// holds it, and echoing it back would put it in every log that records a response body.
/// </summary>
public sealed record ConversationDto(
    Guid Id, string Face, DateTimeOffset ExpiresAt,
    IReadOnlyList<ConversationTurnDto> Turns, PendingActionDto? Pending,
    // The paths the last answer was grounded in, for the links under it (SPEC §3.2). Empty
    // when the answer cited nothing, which is itself something a reader should see.
    IReadOnlyList<string>? Citations = null,
    // What a confirmation-free tool just did (show_project, download_cv): the renderer acts on
    // it - opens the piece, offers the file - and the transcript keeps the sentence.
    ToolOutcomeDto? Outcome = null,
    // The key that continues the conversation. Only ever on the owner's read of their own
    // copilot conversation, so one begun in another tab can be carried on here; a visitor's key
    // is theirs, never handed to anyone, the owner included.
    string? SessionKey = null);

/// <summary>One conversation in the owner's list of transcripts (SPEC §3.2, §11).</summary>
public sealed record ConversationSummaryDto(
    Guid Id, string Face, DateTimeOffset StartedAt, DateTimeOffset LastActivityAt, DateTimeOffset ExpiresAt,
    int Turns, string? FirstQuestion, bool HasPending);

public sealed record NotificationPreferenceDto(
    string Kind, IReadOnlyList<string> Channels, string? QuietFrom, string? QuietTo, string MinimumUrgency);

/// <summary>A subscribed browser. The keys stay on the server; a client needs the id to remove it.</summary>
public sealed record PushSubscriptionDto(Guid Id, string Endpoint, DateTimeOffset AddedAt);

public sealed record NotificationSettingsDto(
    string? TelegramChatId,
    string? PhoneNumber,
    IReadOnlyList<PushSubscriptionDto> PushSubscriptions,
    IReadOnlyList<NotificationPreferenceDto> Preferences);

/// <summary>
/// What the Telegram webhook did with an update. Telegram itself reads only the status; the
/// body is for the person debugging why a press did nothing.
/// </summary>
public sealed record TelegramWebhookReceiptDto(string Outcome);

/// <summary>What the ops webhook did with a delivery: raised, ignored, or could not read it.</summary>
public sealed record OpsWebhookReceiptDto(string Outcome);

public sealed record SuppressionDto(
    string Address, string Reason, string? Detail,
    DateTimeOffset SuppressedAt, DateTimeOffset? ExpiresAt, bool IsActive);

/// <summary>One layer and the Folio layers it is allowed to reach.</summary>
public sealed record LayerDto(string Name, string Responsibility, IReadOnlyList<string> DependsOn);

public sealed record EnforcedRuleDto(string Rule, string EnforcedBy);

public sealed record SuiteResultDto(string Suite, int Checks);

/// <summary>
/// What the API answers at <c>/api/public/architecture</c>: the dependency direction, the rules
/// that are machine-enforced, and the last verified totals. Every number is read rather than
/// written - see <c>IArchitectureReport</c>.
/// </summary>
public sealed record ArchitectureDto(
    string Summary,
    IReadOnlyList<LayerDto> Layers,
    IReadOnlyList<EnforcedRuleDto> EnforcedRules,
    IReadOnlyList<SuiteResultDto> Verification,
    int TotalChecks,
    DateTimeOffset? LastVerifiedAt,
    // The API's routes as the running process maps them, and the stable error codes it can answer
    // with - the colophon's numbers, counted rather than typed, like everything above.
    int? Endpoints = null,
    int? ErrorCodes = null);

/// <summary>
/// One candidate with its shared counts, as SQL returns them. Scoring happens above this: the
/// counting is a database question and the weighting is an editorial one.
/// </summary>
public sealed record RelatedCandidate(
    Folio.Domain.Common.WorkItemId WorkItemId, string Title, string Slug, string Summary,
    IReadOnlyList<Folio.Domain.Common.DisciplineId> Disciplines,
    int SharedThreads, int SharedTechnologies, int SharedTags,
    DateTimeOffset? PublishedAt,
    Abstractions.CoverImageRow? Cover = null,
    IReadOnlyList<Folio.Domain.Work.Translation>? Translations = null);

/// <summary>
/// <paramref name="Reason"/> is part of the contract, not decoration: ARCHITECTURE 02.3 asks for
/// "two, explained by why they are here" rather than a grid of everything.
/// </summary>
public sealed record RelatedWorkDto(
    Guid Id, string Title, string Slug, string Summary,
    bool IsCrossDiscipline, int Score, string Reason,
    // The rail at the foot of a case study is cards, and a card without a cover is a link. Null
    // only when the item has no cover, which a published item cannot lack.
    CoverImageDto? CoverImage = null);

/// <summary>
/// A page that names where it ended rather than how far in it was.
///
/// <para><paramref name="NextCursor"/> is null on the last page - which is how a client knows to
/// stop, without a total it would otherwise need a second query to compute.</para>
/// </summary>
public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor);
