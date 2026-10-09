using Folio.Domain.Common;

namespace Folio.Domain.Visits;

/// <summary>One page, how long it was read, and how far down.</summary>
public sealed record PageVisit(string Path, int DwellMs, int MaxScroll, DateTimeOffset At)
{
    public const int MaxPathLength = 512;

    /// <summary>A day. Longer than any page is read; a value past this is a tab left open.</summary>
    public const int MaxDwellMs = 24 * 60 * 60 * 1000;

    private static readonly char[] QueryOrFragment = ['?', '#'];

    /// <summary>
    /// The page a shared link opens, kept without its address's token. The token is the link -
    /// whoever holds it can open what it shares - so it is never stored as a page; which link it
    /// was is counted on the link itself, under Share links.
    /// </summary>
    public const string SharedLinkPage = "/s";

    /// <summary>The path as a visit keeps it: a shared link's <c>/s/{token}</c> becomes <c>/s</c>.</summary>
    public static string Scrub(string path) =>
        path.StartsWith(SharedLinkPage + "/", StringComparison.Ordinal) ? SharedLinkPage : path;

    public static Result<PageVisit> Create(string? path, int dwellMs, int maxScroll, DateTimeOffset at)
    {
        if (string.IsNullOrWhiteSpace(path) || path[0] != '/')
            return Result<PageVisit>.Fail(new Error("visit.path", "A page visit names a site-relative path."));

        if (path.Length > MaxPathLength)
            return Result<PageVisit>.Fail(new Error("visit.path_too_long",
                $"A path is at most {MaxPathLength} characters."));

        // The path is kept and the query string is not: a search term or a campaign parameter
        // lives after the question mark, and none of them is the page. A shared link's token is
        // in the path itself, and goes too.
        var cut = path.IndexOfAny(QueryOrFragment);
        var bare = Scrub((cut < 0 ? path : path[..cut]).Trim());

        if (dwellMs < 0)
            return Result<PageVisit>.Fail(new Error("visit.dwell_negative", "Dwell time cannot be negative."));

        if (maxScroll is < 0 or > 100)
            return Result<PageVisit>.Fail(new Error("visit.scroll_range", "Scroll depth is a percentage, 0 to 100."));

        return Result<PageVisit>.Ok(new PageVisit(bare, Math.Min(dwellMs, MaxDwellMs), maxScroll, at));
    }
}

/// <summary>
/// One thing the visitor did. <paramref name="Subject"/> is what it was done to - a work item's
/// slug, a block's id, a host - and <paramref name="Value"/> is how much, where that means
/// anything: a video's percentage, a block's index.
/// </summary>
public sealed record InteractionEvent(InteractionKind Kind, string? Subject, int? Value, DateTimeOffset At)
{
    public const int MaxSubjectLength = 200;

    public static Result<InteractionEvent> Create(
        InteractionKind kind, string? subject, int? value, DateTimeOffset at)
    {
        var trimmed = string.IsNullOrWhiteSpace(subject) ? null : subject.Trim();

        if (trimmed is { Length: > MaxSubjectLength })
            return Result<InteractionEvent>.Fail(new Error("visit.subject_too_long",
                $"An event's subject is at most {MaxSubjectLength} characters."));

        if (value is < 0)
            return Result<InteractionEvent>.Fail(new Error("visit.value_negative", "An event's value cannot be negative."));

        return Result<InteractionEvent>.Ok(new InteractionEvent(kind, trimmed, value, at));
    }
}

/// <summary>
/// The campaign parameters a link carried, kept because the owner put them there. Each is
/// capped: a UTM field is a label the owner wrote, not a channel for whatever a URL can hold.
/// </summary>
public sealed record UtmParams(string? Source, string? Medium, string? Campaign)
{
    public const int MaxLength = 100;

    /// <summary>Null when all three are blank - most visits carry no campaign at all.</summary>
    public static Result<UtmParams?> Create(string? source, string? medium, string? campaign)
    {
        var s = Clean(source);
        var m = Clean(medium);
        var c = Clean(campaign);

        if (s is { Length: > MaxLength } || m is { Length: > MaxLength } || c is { Length: > MaxLength })
            return Result<UtmParams?>.Fail(new Error("visit.utm_too_long",
                $"A UTM parameter is at most {MaxLength} characters."));

        return Result<UtmParams?>.Ok(s is null && m is null && c is null ? null : new UtmParams(s, m, c));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
