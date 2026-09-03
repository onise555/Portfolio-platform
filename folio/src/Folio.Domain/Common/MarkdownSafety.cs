using System.Text.RegularExpressions;

namespace Folio.Domain.Common;

/// <summary>
/// What a stored Markdown document is not allowed to contain.
///
/// <para>Markdown permits raw HTML by design, so a case study body is an HTML injection point
/// the moment anything renders it. The specification calls this the main XSS vector and marks
/// the defence mandatory; nothing implemented it, and the content was stored exactly as typed.</para>
///
/// <para>The check runs on the prose only. This is a developer's portfolio: a case study about a
/// web project will legitimately contain <c>&lt;script&gt;</c> inside a fenced code block, and
/// refusing that would break the product's own subject matter. Code fences and inline code are
/// therefore removed before scanning, so the rule reads "no live HTML in the prose", not "never
/// mention HTML".</para>
///
/// <para>Refusal rather than silent stripping, for the reason the rest of this domain refuses
/// rather than corrects: an author who typed something dangerous should be told, not quietly
/// edited into something they did not write.</para>
/// </summary>
public static class MarkdownSafety
{
    /// <summary>
    /// Tags that execute, navigate, or restyle the page around them. Everything else - emphasis,
    /// line breaks, tables - is harmless and stays allowed, because an allowlist of every safe
    /// tag would reject valid writing for no gain.
    /// </summary>
    private static readonly string[] ForbiddenTags =
    [
        "script", "iframe", "object", "embed", "applet", "form", "input", "button",
        "textarea", "select", "style", "link", "meta", "base", "frame", "frameset", "svg", "math"
    ];

    private static readonly Regex FencedCode =
        new(@"^[ \t]*(```|~~~).*?^[ \t]*\1[ \t]*$",
            RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>
    /// A run of backticks closed by a run of the same length. Written this way because Markdown
    /// lets an author use ``two`` to quote a span that itself contains a backtick - and a
    /// single-backtick pattern pairs the first two of those, leaving the rest of the span
    /// looking like prose. That is not hypothetical: it is how one writes about a dangerous URI.
    /// </summary>
    private static readonly Regex InlineCode = new(@"(`+)[^\r\n]*?\1", RegexOptions.Compiled);

    private static readonly Regex IndentedCode =
        new(@"^(?: {4}|\t).*$", RegexOptions.Multiline | RegexOptions.Compiled);

    /// <summary>An attribute like <c>onclick=</c> or <c>onerror=</c>, which is script by another name.</summary>
    private static readonly Regex EventHandler =
        new(@"<[^>]*?\bon[a-z]{3,20}\s*=", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private const string Executable = @"(?:javascript|vbscript|livescript)\s*:";
    private const string HtmlData = @"data:\s*text/html";

    /// <summary>
    /// A dangerous scheme, but only where a URI is actually used: a Markdown link or image
    /// destination, a link reference definition, or an HTML attribute that navigates or loads.
    ///
    /// <para>Scanning the whole document for the bare word instead refuses the sentence "Read
    /// about JavaScript: it is a language" - prose a developer writes constantly. A rule that
    /// fires on ordinary writing is a rule that gets switched off by whoever it blocks, and then
    /// it defends nothing at all.</para>
    /// </summary>
    private static readonly Regex DangerousScheme = new(
        @"(?:\]\s*\(\s*<?\s*" + Executable + ")"
        + @"|(?:^[ \t]*\[[^\]]*\]\s*:\s*<?\s*" + Executable + ")"
        + @"|(?:\b(?:href|src|action|formaction|xlink:href|data)\s*=\s*[""']?\s*" + Executable + ")",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

    /// <summary>
    /// A data URI carrying markup, in the same three positions. A <c>data:image</c> stays
    /// allowed - that is how a small inline diagram is written.
    /// </summary>
    private static readonly Regex HtmlDataUri = new(
        @"(?:\]\s*\(\s*<?\s*" + HtmlData + ")"
        + @"|(?:^[ \t]*\[[^\]]*\]\s*:\s*<?\s*" + HtmlData + ")"
        + @"|(?:\b(?:href|src|action|formaction|xlink:href|data)\s*=\s*[""']?\s*" + HtmlData + ")",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

    /// <summary>
    /// Null when the document is safe to store; the reason it was refused otherwise.
    /// </summary>
    public static Error? Check(string raw)
    {
        var prose = Prose(raw);

        foreach (var tag in ForbiddenTags)
            if (Regex.IsMatch(prose, @"<\s*/?\s*" + tag + @"\b", RegexOptions.IgnoreCase))
                return new Error("markdown.unsafe_html",
                    $"Markdown cannot contain a <{tag}> tag outside a code block.");

        if (EventHandler.IsMatch(prose))
            return new Error("markdown.unsafe_attribute",
                "Markdown cannot contain an inline event handler outside a code block.");

        if (DangerousScheme.IsMatch(prose))
            return new Error("markdown.unsafe_link",
                "Markdown cannot contain a javascript: link outside a code block.");

        if (HtmlDataUri.IsMatch(prose))
            return new Error("markdown.unsafe_link",
                "Markdown cannot contain a data:text/html link outside a code block.");

        return null;
    }

    /// <summary>
    /// The document with every form of code removed, so the scan sees only what a renderer would
    /// turn into live markup. Fenced blocks go first: an inline-code pass run before them would
    /// mangle a fence's own backticks and leave its contents exposed.
    /// </summary>
    private static string Prose(string raw)
    {
        var text = FencedCode.Replace(raw, string.Empty);
        text = IndentedCode.Replace(text, string.Empty);
        return InlineCode.Replace(text, string.Empty);
    }
}
