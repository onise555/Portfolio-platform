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
