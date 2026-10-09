using Folio.Infrastructure.Notifications;
using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The HTML half of an email and the Telegram button, read off the plain text every handler writes.
/// What matters: the conventions turn into structure (two languages, a labelled button, a bare
/// address as a button, a quotation), nothing the text carries can become markup, and a link to a
/// machine Telegram cannot open stays in the words instead of becoming a button Telegram refuses.
/// </summary>
public static class MessageLayoutTests
{
    public static void Run()
    {
        Check.Section("Notifications / an email's HTML half, drawn from its plain text");

        const string reset =
            "Somebody asked to reset the password for this account.\n\n"
            + "https://folio.example/reset-password?token=abc&x=1\n\n"
            + "The link works once.\n\n---\n\n"
            + "ვიღაცამ მოითხოვა ამ ანგარიშის პაროლის აღდგენა.\n\n"
            + "https://folio.example/reset-password?token=abc&x=1";
        var html = MailLayout.Html("Reset your Folio password", reset, "Folio", "onise@example.com");

        Check.True(html.Contains("<html lang=\"en\">", StringComparison.Ordinal), "the page is in the language it opens in");
        Check.True(html.Contains("<div lang=\"ka\">", StringComparison.Ordinal), "and the Georgian half is marked as Georgian, after a rule");
        Check.True(html.Contains(">Set a new password</a>", StringComparison.Ordinal), "a bare reset address becomes a button that says what it does");
        Check.True(html.Contains(">ახალი პაროლის დაყენება</a>", StringComparison.Ordinal), "and in Georgian in the Georgian half");
        Check.True(html.Contains("token=abc&amp;x=1", StringComparison.Ordinal), "the address is escaped where it is written into an attribute");
        Check.True(html.Contains("Or copy this address:", StringComparison.Ordinal), "and is printed under the button for a client that blocks buttons");
        Check.True(!html.Contains("<img", StringComparison.Ordinal) && !html.Contains("<link", StringComparison.Ordinal) && !html.Contains("src=", StringComparison.Ordinal),
            "nothing is loaded from anywhere, so nothing tracks the reader");

        var labelled = MailLayout.Html("Welcome", "Your account is ready.\n\nOpen the admin: https://folio.example/admin", "Folio", "a@b.c");
        Check.True(labelled.Contains(">Open the admin</a>", StringComparison.Ordinal), "a \"Label: address\" line becomes a button with that label");
        Check.True(!labelled.Contains("Open the admin: https://", StringComparison.Ordinal), "and the line itself is not printed as well");

        var answer = MailLayout.Html("A reply", "Nino,\n\nNovember works.\n\nOnise\n\n---\n> Are you free\n> in November?", "Folio", "n@k.c");
        Check.True(answer.Contains("class=\"quote text\"", StringComparison.Ordinal) && answer.Contains("Are you free<br>in November?", StringComparison.Ordinal),
            "quoted lines become one quotation, without their markers");

        var hostile = MailLayout.Html("<b>Subject</b>", "<script>alert(1)</script>\n\nhttps://x.example/\"onmouseover=\"alert(1)", "<i>Brand</i>", "x@y.z");
        Check.True(!hostile.Contains("<script>", StringComparison.Ordinal) && !hostile.Contains("<b>Subject", StringComparison.Ordinal)
                   && !hostile.Contains("<i>Brand", StringComparison.Ordinal) && !hostile.Contains("\"onmouseover", StringComparison.Ordinal),
            "nothing a message carries can become markup: the subject, the brand, the words and the addresses are all escaped");

        Check.Section("Notifications / Telegram's button to act on a notice");

        var (body, open) = TelegramText.SplitOpenLink("New feedback from Nino.\n\nOpen it in the admin: https://folio.example/admin/feedback/1");
        Check.True(open is { Label: "Open it in the admin", Url: "https://folio.example/admin/feedback/1" } && string.Equals(body, "New feedback from Nino.", StringComparison.Ordinal),
            "a closing \"Label: https://...\" line becomes a button and leaves the text");

        var (localBody, localOpen) = TelegramText.SplitOpenLink("New feedback.\n\nOpen it in the admin: https://localhost:4200/admin/feedback/1");
        Check.True(localOpen is null && localBody.Contains("localhost", StringComparison.Ordinal),
            "a link to this machine stays in the text, where it still works, rather than a button Telegram refuses");

        var (plainBody, plainOpen) = TelegramText.SplitOpenLink("A link on your portfolio is broken: https://gone.example/x");
        Check.True(plainOpen is null && plainBody.EndsWith("https://gone.example/x", StringComparison.Ordinal),
            "and an address inside a sentence is left where it is");
    }
}
