using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// The HTML half of every email, drawn from the same plain text the other half carries, so the two
/// can never say different things and no handler has to write a message twice.
///
/// <para>The plain text keeps a few conventions that read naturally as text and become structure
/// here. A line that is <c>---</c> separates two versions of the message (English, then Georgian),
/// drawn as two sections with a rule between them and the Georgian one marked <c>lang="ka"</c>.
/// A line <c>Label: https://...</c> becomes a button with that label; a line that is only an
/// address becomes a button whose label is chosen from where it leads. Lines that start with
/// <c>&gt; </c> are a quotation. Any other address in a sentence becomes a link.</para>
///
/// <para>The look is the site's own (the v12 sheet): cool ink on white, one card with a hairline
/// edge and a 16px radius, a 28px brand tile, an ink button 44px tall with a 10px radius (the
/// site's control height, where the sheet drew 42), the address under
/// every button for a client that blocks buttons, and a dark version for the clients that honour
/// <c>prefers-color-scheme</c>. Tables and inline styles, because that is what mail clients
/// render; nothing is loaded from anywhere, so nothing tracks the reader.</para>
/// </summary>
public static partial class MailLayout
{
    private const string Font = "'Geist','Inter',-apple-system,'Segoe UI',Roboto,'Noto Sans Georgian','Helvetica Neue',Arial,sans-serif";
    private const string Ink = "#0B0C0F";
    private const string Body = "#23252B";
    private const string Muted = "#575C68";
    private const string Faint = "#646974";
    private const string Page = "#F5F6F8";
    private const string Card = "#FFFFFF";
    private const string Border = "#E2E4E9";
    private const string QuoteGround = "#EEF0F3";
    private const string Accent = "#1D4ED8";

    public static string Html(string subject, string body, string brand, string recipient)
    {
        var sections = Sections(body);
        var firstLanguage = sections.Count > 0 && sections[0].Georgian ? "ka" : "en";
        var html = new StringBuilder(4096);

        html.Append("<!doctype html><html lang=\"").Append(firstLanguage).Append("\"><head><meta charset=\"utf-8\">")
            .Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">")
            .Append("<meta name=\"color-scheme\" content=\"light dark\"><meta name=\"supported-color-schemes\" content=\"light dark\">")
            .Append("<title>").Append(E(subject)).Append("</title><style>")
            .Append("body{margin:0;padding:0;background:").Append(Page).Append(";-webkit-text-size-adjust:100%}")
            .Append("a{color:").Append(Accent).Append('}')
            .Append("@media (prefers-color-scheme:dark){")
            .Append("body,.bg{background:#0B0C10!important}.card{background:#15171E!important;border-color:#272A33!important}")
            .Append(".ink{color:#F4F5F8!important}.text{color:#D2D5DC!important}.muted{color:#A0A5B1!important}")
            .Append(".rule{border-color:#272A33!important}.quote{background:#1E2129!important;border-color:#363A46!important}")
            .Append(".btn{background:#F4F5F8!important}.btn a{color:#0B0C10!important}.mark{background:#F4F5F8!important;color:#0B0C10!important}")
            .Append("a{color:#8AB0FF!important}}")
            .Append("@media (max-width:600px){.card{padding:24px 20px!important}.h1{font-size:20px!important}}")
            .Append("</style></head><body class=\"bg\">");

        // The line a mail client shows beside the subject: the message's first sentence, not "View in browser".
        html.Append("<div style=\"display:none;max-height:0;overflow:hidden;opacity:0\">")
            .Append(E(Preheader(sections))).Append("</div>");

        html.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" class=\"bg\" style=\"background:")
            .Append(Page).Append("\"><tr><td align=\"center\" style=\"padding:32px 16px\">")
            .Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"max-width:560px\">");

        // The brand: an ink tile with the first letter, and the name.
        var initial = string.IsNullOrWhiteSpace(brand) ? "F" : brand.Trim()[..1].ToUpperInvariant();
        html.Append("<tr><td style=\"padding:0 4px 16px\"><table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\"><tr>")
            .Append("<td class=\"mark\" width=\"28\" height=\"28\" align=\"center\" style=\"width:28px;height:28px;border-radius:8px;background:")
            .Append(Ink).Append(";color:#FFFFFF;font:600 13px/28px ").Append(Font).Append("\">").Append(E(initial)).Append("</td>")
            .Append("<td class=\"ink\" style=\"padding-left:10px;font:600 15px/1.2 ").Append(Font).Append(";color:").Append(Ink).Append("\">")
            .Append(E(brand)).Append("</td></tr></table></td></tr>");

        html.Append("<tr><td class=\"card\" style=\"background:").Append(Card).Append(";border:1px solid ").Append(Border)
            .Append(";border-radius:16px;padding:32px\">")
            .Append("<h1 class=\"ink h1\" style=\"margin:0 0 20px;font:600 22px/1.3 ").Append(Font)
            .Append(";letter-spacing:-0.01em;color:").Append(Ink).Append("\">").Append(Heading(subject)).Append("</h1>");

        for (var i = 0; i < sections.Count; i++)
        {
            var s = sections[i];
            if (i > 0)
                html.Append("<hr class=\"rule\" style=\"border:0;border-top:1px solid ").Append(Border).Append(";margin:28px 0\">");
            html.Append("<div").Append(s.Georgian ? " lang=\"ka\"" : string.Empty).Append('>');
            foreach (var part in s.Parts) Draw(html, part, s.Georgian);
            html.Append("</div>");
        }

        html.Append("</td></tr>");
        // The footer in the language the message opens in: a notice to a Georgian reader is Georgian throughout.
        html.Append("<tr><td class=\"muted\" style=\"padding:16px 4px 0;font:400 12.5px/1.5 ").Append(Font).Append(";color:").Append(Faint).Append("\">")
            .Append(E(brand)).Append(string.Equals(firstLanguage, "ka", StringComparison.Ordinal) ? " · მიმღები: " : " · sent to ").Append(E(recipient)).Append("</td></tr>");
        html.Append("</table></td></tr></table></body></html>");
        return html.ToString();
    }

    // --- the text, read into sections and parts ---------------------------------------------------

    private enum PartKind { Paragraph, Button, Quotation }

    /// <summary>A paragraph's or a quotation's lines, or a button's label and address.</summary>
    private sealed record Part(PartKind Kind, IReadOnlyList<string> Lines, string? Label = null, string? Url = null)
    {
        public static Part Paragraph(IReadOnlyList<string> lines) => new(PartKind.Paragraph, lines);
        public static Part Quotation(IReadOnlyList<string> lines) => new(PartKind.Quotation, lines);
        public static Part Button(string? label, string url) => new(PartKind.Button, Array.Empty<string>(), label, url);
    }

    private sealed record Section(bool Georgian, IReadOnlyList<Part> Parts);

    private static List<Section> Sections(string body)
    {
        var text = (body ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal);
        var sections = new List<Section>();
        foreach (var chunk in SectionBreak().Split(text))
        {
            var parts = new List<Part>();
            foreach (var para in chunk.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var lines = para.Split('\n');
                if (lines.All(l => l.StartsWith("> ", StringComparison.Ordinal) || string.Equals(l, ">", StringComparison.Ordinal)))
                {
                    parts.Add(Part.Quotation(lines.Select(l => l.Length > 2 ? l[2..] : string.Empty).ToList()));
                    continue;
                }

                // A paragraph may end in a link line; it becomes a button under the words before it.
                var words = new List<string>();
                foreach (var raw in lines)
                {
                    var line = raw.Trim();
                    // "Label: address" is a button only as a paragraph of its own: inside a paragraph
                    // it is a sentence that happens to end in an address ("Home answered 404: ...").
                    var labelled = lines.Length == 1 ? LabelledLink().Match(line) : Match.Empty;
                    if (labelled.Success || BareLink().IsMatch(line))
                    {
                        if (words.Count > 0) { parts.Add(Part.Paragraph(words.ToList())); words.Clear(); }
                        parts.Add(labelled.Success
                            ? Part.Button(labelled.Groups["label"].Value.Trim(), labelled.Groups["url"].Value)
                            : Part.Button(null, line));
                    }
                    else
                    {
                        words.Add(raw);
                    }
                }
                if (words.Count > 0) parts.Add(Part.Paragraph(words));
            }
            if (parts.Count > 0) sections.Add(new Section(GeorgianLetter().IsMatch(chunk), parts));
        }
        return sections;
    }

    private static void Draw(StringBuilder html, Part part, bool georgian)
    {
        switch (part.Kind)
        {
            case PartKind.Paragraph:
                html.Append("<p class=\"text\" style=\"margin:0 0 14px;font:400 15px/1.6 ").Append(Font).Append(";color:").Append(Body).Append("\">")
                    .Append(string.Join("<br>", part.Lines.Select(Linked))).Append("</p>");
                break;

            case PartKind.Quotation:
                html.Append("<div class=\"quote text\" style=\"margin:4px 0 14px;padding:12px 16px;border-left:3px solid ").Append(Border)
                    .Append(";background:").Append(QuoteGround).Append(";border-radius:0 10px 10px 0;font:400 14px/1.6 ").Append(Font)
                    .Append(";color:").Append(Muted).Append("\">")
                    .Append(string.Join("<br>", part.Lines.Select(Linked))).Append("</div>");
                break;

            case PartKind.Button:
                var url = part.Url ?? string.Empty;
                var label = part.Label ?? LabelFor(url, georgian);
                html.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:8px 0 10px\"><tr>")
                    .Append("<td class=\"btn\" style=\"border-radius:10px;background:").Append(Ink).Append("\">")
                    .Append("<a href=\"").Append(E(url)).Append("\" style=\"display:inline-block;padding:13px 20px;border-radius:10px;font:600 15px/1.2 ")
                    .Append(Font).Append(";color:#FFFFFF;text-decoration:none\">").Append(E(label)).Append("</a></td></tr></table>")
                    .Append("<p class=\"muted\" style=\"margin:0 0 16px;font:400 12.5px/1.5 ").Append(Font).Append(";color:").Append(Faint)
                    .Append(";word-break:break-all\">").Append(georgian ? "ან დააკოპირეთ მისამართი: " : "Or copy this address: ")
                    .Append("<a href=\"").Append(E(url)).Append("\" style=\"color:inherit\">").Append(E(url)).Append("</a></p>");
                break;
        }
    }

    /// <summary>What a button that leads somewhere says, when the text did not name it.</summary>
    internal static string LabelFor(string url, bool georgian)
    {
        var path = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.AbsolutePath : url;
        var host = u?.Host ?? string.Empty;
        if (path.StartsWith("/reset-password", StringComparison.OrdinalIgnoreCase)) return georgian ? "ახალი პაროლის დაყენება" : "Set a new password";
        if (path.StartsWith("/confirm-email", StringComparison.OrdinalIgnoreCase)) return georgian ? "მისამართის დადასტურება" : "Confirm this address";
        if (path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)) return georgian ? "ადმინის გახსნა" : "Open the admin";
        if (path.StartsWith("/s/", StringComparison.OrdinalIgnoreCase)) return georgian ? "ბმულის გახსნა" : "Open the link";
        if (host.EndsWith("github.com", StringComparison.OrdinalIgnoreCase)) return georgian ? "GitHub-ზე ნახვა" : "Open it on GitHub";
        return georgian ? "გახსნა" : "Open it";
    }

    private static string Preheader(IReadOnlyList<Section> sections)
    {
        var first = sections.SelectMany(s => s.Parts).FirstOrDefault(p => p.Kind == PartKind.Paragraph);
        var text = first is null ? string.Empty : string.Join(' ', first.Lines);
        return text.Length > 140 ? text[..140].TrimEnd() : text;
    }

    /// <summary>A line, escaped, with every address in it made a link and every number kept with its word.</summary>
    private static string Linked(string line) =>
        InlineLink().Replace(Kept(E(line)), m => $"<a href=\"{m.Value}\" style=\"color:{Accent}\">{m.Value}</a>");

    /// <summary>
    /// "60 minutes", "8 min", "20 Jul": a number and the word after it never part at a line end.
    /// Done here rather than in the words, so every message keeps it - the ones written in this
    /// folder and the ones written elsewhere (a CV link's "14 days") - and the plain text and the
    /// other channels read exactly what the handler wrote.
    /// </summary>
    private static string Kept(string html) =>
        Suffixed().Replace(NumberAndWord().Replace(html, "$1&#160;"), "<span style=\"white-space:nowrap\">$1</span>")
            // "Dato A. · testimonial · ★★★★★": a separator never ends a line or starts one.
            .Replace(" &#183; ", "&#160;&#183;&#160;", StringComparison.Ordinal);

    /// <summary>The subject as a heading: its last two words kept together, so a phone never leaves one alone on a line.</summary>
    private static string Heading(string subject)
    {
        var text = subject.Trim();
        var last = text.LastIndexOf(' ');
        if (last > 0 && text.IndexOf(' ', StringComparison.Ordinal) < last)
            text = string.Concat(text.AsSpan(0, last), "\u00A0", text.AsSpan(last + 1));
        return Kept(E(text));
    }

    private static string E(string s) => WebUtility.HtmlEncode(s ?? string.Empty);

    [GeneratedRegex(@"^---[ \t]*$", RegexOptions.Multiline, 1000)]
    private static partial Regex SectionBreak();

    [GeneratedRegex(@"^(?<label>[^:\n]{2,48}): (?<url>https?://\S+)$", RegexOptions.None, 1000)]
    private static partial Regex LabelledLink();

    [GeneratedRegex(@"^https?://\S+$", RegexOptions.None, 1000)]
    private static partial Regex BareLink();

    [GeneratedRegex(@"https?://[^\s<>&]+(?:&amp;[^\s<>&]+)*", RegexOptions.None, 1000)]
    private static partial Regex InlineLink();

    [GeneratedRegex(@"[Ⴀ-ჿ]", RegexOptions.None, 1000)]
    private static partial Regex GeorgianLetter();

    [GeneratedRegex(@"(?<![\w/.:=?&-])(\d+) (?=\p{L})", RegexOptions.None, 1000)]
    private static partial Regex NumberAndWord();

    /// <summary>
    /// A Latin word and the Georgian case ending hyphened to it - "Folio-ს", "linkedin.com-იდან" -
    /// break as one word: a line that ends "Folio-" and starts the next with "ს" reads as two.
    /// </summary>
    [GeneratedRegex(@"(?<![\w/:.-])([A-Za-z0-9][A-Za-z0-9.]*-[Ⴀ-ჿ]+)", RegexOptions.None, 1000)]
    private static partial Regex Suffixed();
}
