using System.Text.RegularExpressions;
using Folio.Application.Abstractions;
using Folio.Domain.Assistant;

namespace Folio.Infrastructure.Assistant;

/// <summary>
/// The requests a visitor makes in plain words that are tools, not questions: "send me the CV
/// at jane@example.com", "leave a message", "book a call", "open the lantern game". Read with
/// patterns rather than a model so the assistant proposes the right tool with no key
/// configured, and so a test can drive the whole confirm path deterministically. A model, when
/// present, may propose the same tools with better judgement; the aggregate still decides
/// which ones a visitor's face may ask for.
/// </summary>
public static partial class Intents
{
    [GeneratedRegex(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase)]
    private static partial Regex Email();

    [GeneratedRegex(@"\b(cv|resume|résumé)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Cv();

    [GeneratedRegex(@"\b(send|email|mail)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Send();

    [GeneratedRegex(@"\b(download|file|pdf)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Download();

    [GeneratedRegex(@"\b(book|schedule|arrange)\b.{0,20}\b(call|meeting|chat)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Book();

    [GeneratedRegex(@"\b(leave|pass on|tell|message)\b.{0,30}\b(message|owner|him|her|them|onise)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Message();

    [GeneratedRegex(@"\b(open|show)\b\s+(?:me\s+)?(?:the\s+)?([a-z0-9][a-z0-9-]{2,})", RegexOptions.IgnoreCase)]
    private static partial Regex Open();

    [GeneratedRegex(@"\b(?:create|make|mint|new)\b.{0,12}\b(?:share\s*link|link)\b\s+(?:for\s+)?(?<label>[^,.;]+?)(?:[,;]|\s+with\b|\s+and\b|\s*$)", RegexOptions.IgnoreCase)]
    private static partial Regex CreateLink();

    [GeneratedRegex(@"\b(?:publish|put up|release)\b\s+(?:the\s+)?(?<slug>[a-z0-9][a-z0-9-]{2,})", RegexOptions.IgnoreCase)]
    private static partial Regex Publish();

    [GeneratedRegex(@"\b(?:unpublish|take down|withdraw|hide)\b\s+(?:the\s+)?(?<slug>[a-z0-9][a-z0-9-]{2,})", RegexOptions.IgnoreCase)]
    private static partial Regex Unpublish();

    [GeneratedRegex(@"\b(recruiter|engineer|client)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Lens();

    /// <summary>
    /// SPEC 16.3's natural-language commands, for the owner's face: "create a share link for
    /// TBC, subtitle-translator first" proposes the link with that piece highlighted; "publish
    /// x" and "take down x" propose the lifecycle change. Every one is a proposal the owner
    /// confirms - the preview is the pending action, the confirm is the ordinary route.
    /// </summary>
    public static AssistantProposal? ForOwner(string message, IReadOnlyCollection<string> slugs)
    {
        var text = message ?? string.Empty;

        var link = CreateLink().Match(text);
        if (link.Success)
        {
            var label = link.Groups["label"].Value.Trim();
            var pieces = slugs.Where(s => Regex.IsMatch(text, $@"(?<![a-z0-9-]){Regex.Escape(s)}(?![a-z0-9-])", RegexOptions.IgnoreCase)).ToList();
            var fields = new List<(string, string)> { ("label", label) };
            var lens = Lens().Match(text);
            if (lens.Success) fields.Add(("lens", char.ToUpperInvariant(lens.Value[0]) + lens.Value[1..].ToLowerInvariant()));
            var json = Json(fields.ToArray());
            if (pieces.Count > 0)
                json = json[..^1] + ",\"pieces\":" + System.Text.Json.JsonSerializer.Serialize(pieces) + "}";
            return new AssistantProposal(AssistantToolNames.CreateShareLink, json);
        }

        var publish = Publish().Match(text);
        if (publish.Success && slugs.Contains(publish.Groups["slug"].Value.ToLowerInvariant()))
            return new AssistantProposal(AssistantToolNames.PublishWork, Json(("slug", publish.Groups["slug"].Value.ToLowerInvariant())));

        var unpublish = Unpublish().Match(text);
        if (unpublish.Success && slugs.Contains(unpublish.Groups["slug"].Value.ToLowerInvariant()))
            return new AssistantProposal(AssistantToolNames.UnpublishWork, Json(("slug", unpublish.Groups["slug"].Value.ToLowerInvariant())));

        return null;
    }

    public static AssistantProposal? For(ConversationFace face, string message, Func<string, bool> isPublishedSlug)
    {
        if (face != ConversationFace.Visitor) return null;
        var text = message ?? string.Empty;

        if (Cv().IsMatch(text))
        {
            var email = Email().Match(text);
            if (Send().IsMatch(text) && email.Success)
                return new AssistantProposal(AssistantToolNames.SendCv, Json(("email", email.Value)));
            if (Download().IsMatch(text))
                return new AssistantProposal(AssistantToolNames.DownloadCv, "{}");
        }

        if (Book().IsMatch(text))
        {
            var email = Email().Match(text);
            return new AssistantProposal(AssistantToolNames.BookCall,
                email.Success ? Json(("email", email.Value)) : "{}");
        }

        if (Message().IsMatch(text))
        {
            var email = Email().Match(text);
            var body = text.Contains(':') ? text[(text.IndexOf(':') + 1)..].Trim() : text.Trim();
            return new AssistantProposal(AssistantToolNames.LeaveMessage,
                email.Success ? Json(("body", body), ("email", email.Value)) : Json(("body", body)));
        }

        var open = Open().Match(text);
        if (open.Success && isPublishedSlug(open.Groups[1].Value.ToLowerInvariant()))
            return new AssistantProposal(AssistantToolNames.ShowProject, Json(("slug", open.Groups[1].Value.ToLowerInvariant())));

        return null;
    }

    private static string Json(params (string Key, string Value)[] fields) =>
        "{" + string.Join(",", fields.Select(f => $"\"{f.Key}\":{System.Text.Json.JsonSerializer.Serialize(f.Value)}")) + "}";
}
