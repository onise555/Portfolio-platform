namespace Folio.Application.Contracts;

public sealed record OwnerReplyDto(string Text, DateTimeOffset At);

public sealed record FeedbackPublicDto(
    Guid Id, string Kind, string AuthorName, string? AuthorContext,
    int? Rating, string Body, DateTimeOffset SubmittedAt,
    Guid? WorkItemId, OwnerReplyDto? Reply);

public sealed record FeedbackAdminDto(
    FeedbackPublicDto Content, string Status, string Source,
    string? AuthorEmail, string? RejectionReason);
