namespace Folio.Infrastructure.Notifications;

/// <summary>
/// An SMS from a notice: the subject and the words on one line, cut to what one message holds, and
/// the notice's link kept whole at the end - on a lock screen it is the one thing worth tapping.
///
/// <para>What one message holds depends on the encoding the carrier must use. GSM-7 carries 160
/// characters; a single character outside it - a Georgian letter, a curly quote - turns the whole
/// message into UCS-2, which carries 70. A link is about seventy characters on its own, so when the
/// words and the link would not share one message, two are allowed (153 or 67 each, the rest is
/// the header that joins them) rather than cutting the link the notice exists to carry.</para>
/// </summary>
public static class SmsText
{
    private const string Gsm7 =
        "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";

    public static string Compose(string subject, string body)
    {
        var (words, link) = SplitLink(body ?? string.Empty);
        var line = string.Join(' ', words.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var text = Plain(string.IsNullOrWhiteSpace(subject) ? line : $"{subject.Trim()}: {line}");

        var gsm = (text + (link ?? string.Empty)).All(c => Gsm7.Contains(c, StringComparison.Ordinal));
        var single = gsm ? 160 : 70;
        var room = link is null ? single : single - link.Length - 1;
        if (link is not null && room < 24) room = (gsm ? 306 : 134) - link.Length - 1;

        var more = gsm ? "..." : "…";
        if (text.Length > room) text = text[..Math.Max(0, room - more.Length)].TrimEnd() + more;
        return link is null ? text : $"{text} {link}";
    }

    /// <summary>
    /// The typography a page wants and GSM-7 lacks, said with what it has: one middle dot or dash
    /// would otherwise turn an English message into UCS-2 and cut its room from 160 to 70.
    /// </summary>
    private static string Plain(string text) => text
        .Replace('·', '-').Replace('—', '-').Replace('–', '-')
        .Replace('“', '"').Replace('”', '"').Replace('„', '"').Replace('‘', '\'').Replace('’', '\'')
        .Replace("…", "...", StringComparison.Ordinal).Replace('★', '*').Replace('☆', '-');

    /// <summary>The words, and the address of a closing "Label: http(s)://..." paragraph when there is one.</summary>
    private static (string Words, string? Link) SplitLink(string body)
    {
        var text = body.TrimEnd();
        var cut = text.LastIndexOf("\n\n", StringComparison.Ordinal);
        if (cut < 0) return (text, null);
        var last = text[(cut + 2)..];
        var at = last.IndexOf(": http", StringComparison.Ordinal);
        if (at <= 0 || last.Contains('\n', StringComparison.Ordinal)) return (text, null);
        var url = last[(at + 2)..].Trim();
        return url.Contains(' ', StringComparison.Ordinal) ? (text, null) : (text[..cut], url);
    }
}
