using Folio.Domain.Common;

namespace Folio.Domain.Work;

/// <summary>
/// One work item said again in another language.
///
/// <para>SPEC 19 sets the shape: English is the primary language because the audience is
/// recruiters, including international ones, and a Georgian version exists <em>per work item</em>
/// and is optional. So this is a translation of a specific piece of work, not a parallel site -
/// which is why it hangs off the work item and why a missing one is normal rather than an error.
/// A page with no Georgian version falls back to the English it was written in.</para>
///
/// <para>Deliberately not a general "LocalizedText" wrapper around every string. Two documents
/// once claimed the platform had one; it never did, and building it would mean translating field
/// names and enum labels that nobody reads in either language. The title and the summary are
/// what a visitor actually reads before deciding to open something.</para>
/// </summary>
public sealed record Translation(string Language, string Title, string Summary)
{
    public const int MaxTitleLength = 120;
    public const int MaxSummaryLength = 400;

    /// <summary>
    /// The languages a translation may be written in. A short closed list rather than any ISO
    /// code: every value here has to be a language somebody will actually write, and an open
    /// field would collect typos that render as their own empty language.
    /// </summary>
    public static readonly string[] Supported = ["ka", "en"];

    public static Result<Translation> Create(string? language, string? title, string? summary)
    {
        var code = (language ?? string.Empty).Trim().ToLowerInvariant();

        if (!Supported.Contains(code, StringComparer.Ordinal))
            return Result<Translation>.Fail(new Error("translation.language",
                $"Supported languages are {string.Join(", ", Supported)}."));

        if (string.IsNullOrWhiteSpace(title))
            return Result<Translation>.Fail(new Error("translation.title", "A translated title is required."));

        if (title.Trim().Length > MaxTitleLength)
            return Result<Translation>.Fail(new Error("translation.title",
                $"A translated title is at most {MaxTitleLength} characters."));

        if (string.IsNullOrWhiteSpace(summary))
            return Result<Translation>.Fail(new Error("translation.summary", "A translated summary is required."));

        if (summary.Trim().Length > MaxSummaryLength)
            return Result<Translation>.Fail(new Error("translation.summary",
                $"A translated summary is at most {MaxSummaryLength} characters."));

        return Result<Translation>.Ok(new Translation(code, title.Trim(), summary.Trim()));
    }
}
