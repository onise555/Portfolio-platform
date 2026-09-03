using System.Text;

namespace Folio.Application.Common;

/// <summary>
/// A position in the public work list, encoded so a client can hand it back without reading it.
///
/// <para>Offset paging is unstable on a list that changes: publish one item while somebody is on
/// page one, and page two either repeats an entry or skips one. Neither is visible to the reader
/// as an error - the list simply lies. A cursor names the last row seen rather than a count of
/// rows skipped, so the next page continues from where the reader actually is.</para>
///
/// <para>The key is <c>(PublishedAt, Slug)</c>. The timestamp alone is not unique - two items
/// published in the same import share it - and a non-unique cursor drops every row after the
/// first of a tie.</para>
///
/// <para>The tiebreak is the slug rather than the id, and the reason is that the id version did
/// not run. <c>Guid</c> has no comparison operator in C#, so the query had to reach for
/// <c>CompareTo</c> on a value-converted property, and EF could translate neither: every request
/// to this route answered 500. Nothing noticed, because nothing had called it. The slug is unique
/// per portfolio by a database index, orders naturally as text on both providers, and is the one
/// column that satisfies the requirement above while also being expressible in SQL.</para>
/// </summary>
public sealed record WorkCursor(DateTimeOffset PublishedAt, string Slug)
{
    /// <summary>
    /// Base64 of the two parts. Opaque on purpose: a client that parsed it would come to depend
    /// on the sort key, and the sort key is this system's business to change.
    /// </summary>
    public string Encode() =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{PublishedAt.UtcTicks}:{Slug}"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// Null for anything that is not a cursor this system wrote. A malformed one is treated as
    /// "start from the beginning" rather than as an error: it is the kind of thing a stale
    /// bookmark produces, and a 400 there helps nobody.
    /// </summary>
    public static WorkCursor? Decode(string? encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded)) return null;

        try
        {
            var padded = encoded.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - (padded.Length % 4)) % 4);

            // Split once: a slug cannot contain a colon, so anything after the first one is
            // the whole of it.
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(padded)).Split(':', 2);

            if (parts.Length != 2
                || !long.TryParse(parts[0], out var ticks)
                || parts[1].Length == 0)
                return null;

            return new WorkCursor(new DateTimeOffset(ticks, TimeSpan.Zero), parts[1]);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
