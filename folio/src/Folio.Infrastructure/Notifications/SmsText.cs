using System.Text.RegularExpressions;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// An SMS from a notice: the subject and the words on one line, cut to what one message holds, and
/// the notice's link kept whole at the end - on a lock screen it is the one thing worth tapping.
///
/// <para>What one message holds depends on the encoding the carrier must use. GSM-7 carries 160
/// characters; a single character outside it - a Georgian letter, a curly quote - turns the whole
/// message into UCS-2, which carries 70. A link is about seventy characters on its own, so when the
/// words and the link would not share one message, two are allowed (153 or 67 each, the rest is
/// the header that joins them) rather than cutting the link the notice exists to carry. "Would not
/// share" means the subject and a few words after it: a Georgian notice with a forty-character link
/// once went as one message reading "ახალი შესვლა თქვენს Foli…" and the address, which said
/// nothing at all.</para>
///
/// <para>The lines of the notice become sentences ("Ana G. - private note. Contact: ...") rather
/// than a run of words with the line breaks taken out, and a cut falls between words.</para>
/// </summary>
public static partial class SmsText
{
    private const string Gsm7 =
        "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";

    /// <summary>GSM-7's extension table: each of these is an escape and a character, two of the 160.</summary>
    private const string Gsm7Extension = "^{}\\[~]|€\f";

    /// <summary>What the words keep after the subject before one message is not worth sending.</summary>
    private const int FewWords = 24;

    public static string Compose(string subject, string body)
    {
        var (words, link) = NoticeText.SplitOpenLink(body ?? string.Empty);
        var line = NoticeText.OneLine(words);
        var lead = string.IsNullOrWhiteSpace(subject) ? string.Empty : Plain(subject.Trim()) + ": ";
        var text = lead + Plain(line);

        var gsm = IsGsm7(text + (link ?? string.Empty));
        var single = gsm ? 160 : 70;
        var tail = link is null ? 0 : Length(link, gsm) + 1;
        var room = single - tail;

        // One message when everything fits, or when what fits still says the subject and something
        // after it; two when it would not.
        if (Length(text, gsm) > room && room < Math.Min(Length(text, gsm), Length(lead, gsm) + FewWords))
            room = (gsm ? 306 : 134) - tail;

        text = Cut(text, room, gsm);
        return link is null ? text : $"{text} {link}";
    }

    /// <summary>The text, or as much of it as <paramref name="room"/> holds, cut between words.</summary>
    private static string Cut(string text, int room, bool gsm)
    {
        if (Length(text, gsm) <= room) return text;

        var more = gsm ? "..." : "…";
        var keep = Math.Max(0, room - more.Length);
        while (keep > 0 && Length(text[..keep], gsm) > room - more.Length) keep--;

        var cut = text[..keep];
        var space = cut.LastIndexOf(' ');
        // Back to the last word boundary, unless that throws away most of what fitted.
        if (space > keep * 2 / 3) cut = cut[..space];
        cut = cut.TrimEnd(' ', ',', ';', ':', '-');

        // A cut that lands at the end of a sentence ends with its full stop: "...@example.com..."
        // would read as part of the address.
        return cut.EndsWith('.') ? cut : cut + more;
    }

    private static bool IsGsm7(string text) =>
        text.All(c => Gsm7.Contains(c, StringComparison.Ordinal) || Gsm7Extension.Contains(c, StringComparison.Ordinal));

    /// <summary>Characters as the carrier counts them: septets in GSM-7, UTF-16 units in UCS-2.</summary>
    private static int Length(string text, bool gsm) =>
        gsm ? text.Length + text.Count(c => Gsm7Extension.Contains(c, StringComparison.Ordinal)) : text.Length;

    /// <summary>
    /// The typography a page wants and GSM-7 lacks, said with what it has: one middle dot or dash
    /// would otherwise turn an English message into UCS-2 and cut its room from 160 to 70. A row
    /// of stars is said as the score it draws.
    /// </summary>
    private static string Plain(string text) => Stars().Replace(text, m => $"{m.Value.Count(c => c == '★')}/5")
        .Replace('·', '-').Replace('—', '-').Replace('–', '-')
        .Replace('“', '"').Replace('”', '"').Replace('„', '"').Replace('‘', '\'').Replace('’', '\'')
        .Replace("…", "...", StringComparison.Ordinal).Replace('\u00A0', ' ');

    [GeneratedRegex("[★☆]{5}", RegexOptions.None, 1000)]
    private static partial Regex Stars();
}

/// <summary>
/// The two readings of a notice's text that every short channel shares: its closing
/// "Label: https://..." paragraph taken off as the place to open, and its lines said as one.
/// </summary>
public static class NoticeText
{
    /// <summary>
    /// The words, and the address of a closing "Label: http(s)://..." paragraph when there is one -
    /// or of a closing line that is an address and nothing else, as a failed build's run is.
    /// </summary>
    public static (string Words, string? Link) SplitOpenLink(string body)
    {
        var text = (body ?? string.Empty).TrimEnd();
        var cut = text.LastIndexOf("\n\n", StringComparison.Ordinal);
        if (cut >= 0)
        {
            var last = text[(cut + 2)..];
            var at = last.IndexOf(": http", StringComparison.Ordinal);
            if (at > 0 && !last.Contains('\n', StringComparison.Ordinal))
            {
                var url = last[(at + 2)..].Trim();
                if (!url.Contains(' ', StringComparison.Ordinal)) return (text[..cut], url);
            }
        }

        var line = text.LastIndexOf('\n');
        var bare = text[(line + 1)..].Trim();
        return line > 0 && IsAddress(bare) ? (text[..line].TrimEnd(), bare) : (text, null);
    }

    private static bool IsAddress(string text) =>
        !text.Contains(' ', StringComparison.Ordinal)
        && Uri.TryCreate(text, UriKind.Absolute, out var u)
        && (string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) || string.Equals(u.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal));

    /// <summary>
    /// Every line and paragraph as one line of sentences: a line that ends without punctuation is
    /// closed with a full stop, so "private note" and "Contact: ..." do not run together.
    /// </summary>
    public static string OneLine(string text)
    {
        var lines = (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var joined = new System.Text.StringBuilder();
        for (var i = 0; i < lines.Length; i++)
        {
            joined.Append(lines[i]);
            if (i < lines.Length - 1) joined.Append(EndsSentence(lines[i]) ? " " : ". ");
        }
        return joined.ToString();
    }

    private static bool EndsSentence(string line) =>
        line.Length > 0 && ".!?:;,…\"“”„»".Contains(line[^1], StringComparison.Ordinal);
}
