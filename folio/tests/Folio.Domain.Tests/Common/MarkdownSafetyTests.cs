using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The stored-XSS defence, and - just as important - the writing it must not refuse.
///
/// <para>A sanitiser that blocks every attack and also blocks a case study about web security
/// is not usable on a developer's portfolio. Both halves are asserted here, and the second half
/// is the one that would actually be discovered by the author, at the worst moment.</para>
/// </summary>
public static class MarkdownSafetyTests
{
    public static void Run()
    {
        Check.Section("Markdown safety / what must be refused");

        Check.Fails(Markdown.Create("Hello <script>alert(1)</script>"),
            "markdown.unsafe_html", "a script tag is refused");
        Check.Fails(Markdown.Create("<SCRIPT SRC=//evil.example></SCRIPT>"),
            "markdown.unsafe_html", "and in upper case, since HTML is case-insensitive");
        Check.Fails(Markdown.Create("text < script >alert(1)</ script >"),
            "markdown.unsafe_html", "and with whitespace inside the tag");
        Check.Fails(Markdown.Create("<iframe src=\"//evil.example\"></iframe>"),
            "markdown.unsafe_html", "an iframe is refused");
        Check.Fails(Markdown.Create("<object data=\"x\"></object>"),
            "markdown.unsafe_html", "an object is refused");
        Check.Fails(Markdown.Create("<style>body{display:none}</style>"),
            "markdown.unsafe_html", "a style block is refused");
        Check.Fails(Markdown.Create("<base href=\"//evil.example\">"),
            "markdown.unsafe_html", "a base tag is refused - it rewrites every relative link");
        Check.Fails(Markdown.Create("<form action=\"//evil.example\"><input name=\"p\"></form>"),
            "markdown.unsafe_html", "a form is refused - a convincing fake login is still a login");
        Check.Fails(Markdown.Create("<svg onload=alert(1)>"),
            "markdown.unsafe_html", "an svg is refused - it carries script in several ways");

        Check.Fails(Markdown.Create("<img src=x onerror=alert(1)>"),
            "markdown.unsafe_attribute", "an event handler is refused even on an allowed tag");
        Check.Fails(Markdown.Create("<div ONMOUSEOVER = 'steal()'>hover</div>"),
            "markdown.unsafe_attribute", "and with odd casing and spacing around the equals");

        Check.Fails(Markdown.Create("[click me](javascript:alert(1))"),
            "markdown.unsafe_link", "a javascript: link destination is refused");
        Check.Fails(Markdown.Create("[click me](JaVaScRiPt&#58;alert(1))".Replace("&#58;", ":")),
            "markdown.unsafe_link", "and in mixed case");
        Check.Fails(Markdown.Create("[click](javascript : alert(1))"),
            "markdown.unsafe_link", "and with space before the colon");
        Check.Fails(Markdown.Create("[click](vbscript:msgbox)"),
            "markdown.unsafe_link", "vbscript: is refused too");
        Check.Fails(Markdown.Create("[click](data:text/html;base64,PHNjcmlwdD4=)"),
            "markdown.unsafe_link", "a data:text/html link is refused");

        Check.Section("Markdown safety / the writing it must still accept");

        // The reason the check ignores code. This is a developer's portfolio: the single most
        // likely thing to be written about is the exact markup the rule forbids elsewhere.
        Check.Ok(Markdown.Create("The bug was this:\n\n```html\n<script>alert(1)</script>\n```\n"),
            "a script tag inside a fenced code block is fine - it is the subject, not the payload");
        Check.Ok(Markdown.Create("Use `<iframe>` sparingly."),
            "and inside inline code");
        Check.Ok(Markdown.Create("Indented sample:\n\n    <form action=\"/login\"></form>\n"),
            "and inside an indented code block");
        Check.Ok(Markdown.Create("Never write ``[x](javascript:alert(1))`` in a link."),
            "a javascript: URI quoted as inline code is fine");
        Check.Ok(Markdown.Create("~~~js\nwindow.onerror = () => {};\n~~~"),
            "a tilde fence is understood as well as a backtick fence");

        // The fence must be removed before inline code is, or a fence's own backticks pair up
        // with each other and leave the dangerous middle exposed to nothing at all.
        Check.Ok(Markdown.Create("```\n<script>a</script>\n```\n\nand `<b>` inline\n"),
            "a fence followed by inline code is handled in the right order");

        Check.Ok(Markdown.Create("A normal paragraph with **bold**, a [link](/work), and an ![image](/x.png)."),
            "ordinary markdown is untouched");
        Check.Ok(Markdown.Create("Line one.<br>Line two, with <em>emphasis</em> and <sub>2</sub>."),
            "harmless inline HTML is still allowed - the rule blocks execution, not markup");
        Check.Ok(Markdown.Create("Read about JavaScript: it is a language."),
            "the word JavaScript followed by a colon in prose is not a javascript: URI");
        Check.Ok(Markdown.Create("![diagram](data:image/png;base64,iVBORw0KGgo=)"),
            "a data: image is allowed - only data:text/html carries markup");

        Check.Section("Markdown safety / the existing limits still hold");

        Check.Fails(Markdown.Create("   "), "markdown.empty", "blank content is still refused");
        Check.Fails(Markdown.Create(new string('x', Markdown.MaxLength + 1)),
            "markdown.too_long", "over-long content is still refused");
    }
}
