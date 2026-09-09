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

        // An email is the login identity here, and the query that finds a user is a plain equality
        // - so without this, which case somebody typed decides whether they can sign in, and the
        // answer differs by provider. Measured: LocalDB's default collation is CI_AS and treats
        // these two as one account, refusing the second registration; SQLite compares TEXT
        // case-sensitively and treats them as two people, so the lookup misses, sign-in fails, and
        // a second account registers over the first one's address. The domain settles it rather
        // than the database, exactly as Slug already does.
        var typedLoudly = EmailAddress.Create("Onise@Example.COM");
        Check.Ok(typedLoudly, "an address typed in mixed case is accepted");

        Check.True(typedLoudly.Value.Value == "onise@example.com",
            $"and is stored lower-cased ({typedLoudly.Value.Value})");

        Check.True(typedLoudly.Value == EmailAddress.Create("onise@example.com").Value,
            "so the same address typed two ways is one identity on every provider");

        Check.Ok(WebUrl.Create("https://github.com/onise"), "https url accepted");
        Check.Fails(WebUrl.Create("ftp://x.dev"), "url.invalid", "non-http scheme rejected");

        Check.Fails(Markdown.Create("  "), "markdown.empty", "blank markdown rejected");
    }
}
