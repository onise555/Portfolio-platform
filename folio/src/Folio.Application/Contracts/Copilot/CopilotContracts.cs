namespace Folio.Application.Contracts;

/// <summary>SPEC 16.3's first row: the week in numbers, against the week before.</summary>
public sealed record DigestDto(
    DateOnly WeekStart, DateOnly WeekEnd,
    int Visits, int VisitsBefore, int? ChangePercent,
    string? TopReferrer, string? TopPage, int CvDownloads, int PendingFeedback,
    string Sentence);

/// <summary>One thing worth the owner's attention: what kind, the sentence, and where to look.</summary>
public sealed record InsightDto(string Kind, string Text, string? Path = null);

public sealed record CopilotInsightsDto(DigestDto Digest, IReadOnlyList<InsightDto> Insights);

/// <summary>A reply the owner edits and posts; never posted by itself.</summary>
public sealed record ReplyDraftDto(string Text, string DraftedBy);

public sealed record MatchedWorkDto(Guid Id, string Title, string Slug, int Score, IReadOnlyList<string> Terms);

/// <summary>SPEC 12.3: the job text matched against the work, and the link made for the interview.</summary>
public sealed record InterviewPrepDto(
    IReadOnlyList<string> Terms, IReadOnlyList<MatchedWorkDto> Matches,
    Guid? ShareLinkId, string? Url, string? Label);
