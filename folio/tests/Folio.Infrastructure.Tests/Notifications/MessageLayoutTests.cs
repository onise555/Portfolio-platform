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

        Check.True(MailLayout.Html("Your week, 20 Jul to 26 Jul", "The link works for about 60 minutes.", "Folio", "a@b.c").Contains("20&#160;Jul to 26&#160;Jul", StringComparison.Ordinal)
                   && MailLayout.Html("S", "The link works for about 60 minutes.", "Folio", "a@b.c").Contains("60&#160;minutes", StringComparison.Ordinal),
            "a number keeps the word after it on its line, in the heading and the words");

        var listed = MailLayout.Html("Your Folio account has a new address", "Dato A. (Founder) · testimonial · ★★★★★", "Folio", "a@b.c");
        Check.True(listed.Contains("(Founder)&#160;&#183;&#160;testimonial&#160;&#183;&#160;★★★★★", StringComparison.Ordinal),
            "a list's separator never ends a line");
        Check.True(listed.Contains("a new&#160;address</h1>", StringComparison.Ordinal),
            "and a heading never leaves its last word alone on a line");

        var suffixed = MailLayout.Html("ახალი შესვლა თქვენს Folio-ს ანგარიშში", "DE, www.linkedin.com-იდან, 8 min. https://folio.example/a-b", "Folio", "a@b.c");
        Check.True(suffixed.Contains("<span style=\"white-space:nowrap\">Folio-ს</span>&#160;ანგარიშში", StringComparison.Ordinal)
                   && suffixed.Contains("<span style=\"white-space:nowrap\">www.linkedin.com-იდან</span>", StringComparison.Ordinal)
                   && suffixed.Contains("href=\"https://folio.example/a-b\"", StringComparison.Ordinal),
            "a Latin word keeps its Georgian case ending on its line, and an address is left whole");
        Check.True(MailLayout.Html("კეთილი იყოს თქვენი მობრძანება Folio-ში", "x", "Folio", "a@b.c").Contains("მობრძანება&#160;<span style=\"white-space:nowrap\">Folio-ში</span></h1>", StringComparison.Ordinal),
            "and the heading's glue never lands inside the markup that keeps it");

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

        Check.Section("Notifications / an SMS that fits, with its link whole");

        var englishSms = SmsText.Compose("New feedback",
            "Tamar B. (Art director) · private note\nContact: tamar.b@example.com\n\nLoved the storyboard for Signal Loss. Could we talk about a series of three for spring?\n\nOpen it in the admin: https://onise.dev/admin/feedback/65b5400d-75a7-4234-8da1-ed68dc36a246");
        Check.True(englishSms.EndsWith(" https://onise.dev/admin/feedback/65b5400d-75a7-4234-8da1-ed68dc36a246", StringComparison.Ordinal)
                   && englishSms.StartsWith("New feedback: Tamar B.", StringComparison.Ordinal) && !englishSms.Contains('\n', StringComparison.Ordinal),
            "the subject leads, the words are one line, and the link ends it whole");
        Check.True(englishSms.Length <= 160, $"and an English notice is one GSM-7 message, its middle dots said as dashes ({englishSms.Length} characters)");

        var georgianSms = SmsText.Compose("ახალი გამოხმაურება", "თამარ ბ. · პირადი შენიშვნა\n\nმომეწონა სცენარის დაფა. ვისაუბროთ სერიაზე?\n\nადმინში გახსნა: https://onise.dev/admin/feedback/1");
        Check.True(georgianSms.Length <= 134 && georgianSms.EndsWith("https://onise.dev/admin/feedback/1", StringComparison.Ordinal),
            $"a Georgian SMS counts in UCS-2 and still keeps its link ({georgianSms.Length} characters)");

        Check.True(englishSms.Contains("private note. Contact: tamar.b@example.com.", StringComparison.Ordinal),
            $"its lines are said as sentences, not run together ({englishSms})");
        var words = englishSms[..englishSms.IndexOf(" https://", StringComparison.Ordinal)];
        var lastWord = words.Split(' ')[^1].TrimEnd('.');
        Check.True("Tamar B. (Art director) private note Contact: tamar.b@example.com Loved the storyboard for Signal Loss. Could we talk about a series of three for spring?"
                .Split(' ').Select(w => w.TrimEnd('.', '?')).Contains(lastWord, StringComparer.Ordinal),
            $"and the cut falls between words, a whole sentence ending on its full stop ({words})");

        var shortLinkKa = SmsText.Compose("ახალი შესვლა თქვენს Folio-ს ანგარიშში",
            "თქვენს ანგარიშში შევიდნენ: iPhone · Safari, Tbilisi, GE. თუ ეს თქვენ იყავით, არაფერია გასაკეთებელი.\n\nნახეთ, სად ხართ შესული: http://localhost:4200/admin/account#sessions");
        Check.True(shortLinkKa.StartsWith("ახალი შესვლა თქვენს Folio-ს ანგარიშში: თქვენს ანგარიშში", StringComparison.Ordinal)
                   && shortLinkKa.Length is > 70 and <= 134,
            $"a Georgian notice whose link leaves room for less than its subject takes two messages, not one that says nothing ({shortLinkKa.Length}: {shortLinkKa})");

        Check.True(SmsText.Compose("New feedback", "Dato A. · testimonial · ★★★★☆\n\nGood.").StartsWith("New feedback: Dato A. - testimonial - 4/5. Good.", StringComparison.Ordinal),
            "and a row of stars is said as the score it draws");

        var build = SmsText.Compose("A build failed", "The \"verify\" workflow failed.\nhttps://github.com/onise/folio/actions/runs/42");
        Check.True(build == "A build failed: The \"verify\" workflow failed. https://github.com/onise/folio/actions/runs/42",
            $"a closing line that is an address is the link, kept whole at the end ({build})");

        var shortSms = SmsText.Compose("Somebody opened your link", "\"For Lumen Studio\" was opened again.");
        Check.True(string.Equals(shortSms, "Somebody opened your link: \"For Lumen Studio\" was opened again.", StringComparison.Ordinal),
            "and a notice without a link is its subject and words, uncut");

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
