using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class PrimitivesTests
{
    public static void Run()
    {
        Check.Section("Primitives");

        var slug = Slug.Create("  My Cool  Project!! ");
        Check.Ok(slug, "slug normalizes messy input");
        Check.True(slug.Value.Value == "my-cool-project", $"slug value is 'my-cool-project' (got '{slug.Value.Value}')");

        Check.Fails(Slug.Create("ქართული"), "slug.too_short", "non-latin slug rejected after normalization");
        Check.Fails(Slug.Create("ab"), "slug.too_short", "too-short slug rejected");
        Check.Fails(Slug.Create(new string('a', 100)), "slug.too_long", "too-long slug rejected");

        var range = DateRange.Create(new DateOnly(2025, 1, 1), null);
        Check.Ok(range, "ongoing range allowed");
        Check.True(range.Value.IsOngoing, "ongoing range reports IsOngoing");
        Check.Fails(DateRange.Create(new DateOnly(2025, 5, 1), new DateOnly(2025, 1, 1)),
            "range.end_before_start", "inverted range rejected");

        Check.Ok(EmailAddress.Create("onise@example.com"), "valid email accepted");
        Check.Fails(EmailAddress.Create("not-an-email"), "email.invalid", "invalid email rejected");

        Check.Ok(WebUrl.Create("https://github.com/onise"), "https url accepted");
        Check.Fails(WebUrl.Create("ftp://x.dev"), "url.invalid", "non-http scheme rejected");

        Check.Fails(Markdown.Create("  "), "markdown.empty", "blank markdown rejected");
    }
}
