namespace Folio.Application.Contracts;

public sealed record OwnerReplyDto(string Text, DateTimeOffset At);

public sealed record FeedbackPublicDto(
    Guid Id, string Kind, string AuthorName, string? AuthorContext,
    int? Rating, string Body, DateTimeOffset SubmittedAt,
    Guid? WorkItemId, OwnerReplyDto? Reply);

/// <summary>
/// The moderation view. <c>ConsentedAt</c> and <c>ConsentText</c> are here because this is the
/// screen where somebody decides to publish another person's words under their own name, and the
/// domain records the consent precisely so that decision can be made on evidence. Both were
/// stored and neither was readable: the owner had to approve a testimonial without being able to
/// see whether its author had agreed, or to what wording.
/// </summary>
public sealed record FeedbackAdminDto(
    FeedbackPublicDto Content, string Status, string Source,
    string? AuthorEmail, string? RejectionReason,
    DateTimeOffset? ConsentedAt = null, string? ConsentText = null,
    // SPEC §3.5: what the automatic screening decided and why, or nothing if nothing screened it.
    string? Screening = null, string? ScreeningNote = null, DateTimeOffset? ScreenedAt = null,
    // Where it came from (SPEC §4.4's rule): a country, a referrer host, the page on this site.
    string? Country = null, string? ReferrerHost = null, string? Page = null,
    // When it went up, and who moderated it when. Withdrawn tells a testimonial taken back down
    // from one rejected before it was ever shown - the status alone says Rejected for both.
    DateTimeOffset? PublishedAt = null, DateTimeOffset? ModeratedAt = null, Guid? ModeratedBy = null,
    bool Withdrawn = false,
    // The title of the piece it is about; null when it is about the portfolio.
    string? WorkTitle = null);
