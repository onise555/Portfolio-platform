using System.Text.RegularExpressions;

namespace Folio.Domain.Common;

public sealed record Slug
{
    public const int MinLength = 3;
    public const int MaxLength = 80;

    private Slug(string value) => Value = value;

    public string Value { get; }

    // Ordering, so a keyset cursor can name a boundary. Ordinal because the database orders the
    // stored text and the two have to agree: a culture-aware comparison here and a byte
    // comparison there would put the page boundary in a different place from the sort.
    public static bool operator <(Slug left, Slug right) =>
        string.CompareOrdinal(left.Value, right.Value) < 0;

    public static bool operator >(Slug left, Slug right) =>
        string.CompareOrdinal(left.Value, right.Value) > 0;

    public static bool operator <=(Slug left, Slug right) => !(left > right);

    public static bool operator >=(Slug left, Slug right) => !(left < right);

    public static Result<Slug> Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Result<Slug>.Fail(new Error("slug.empty", "Slug is required."));

        var s = raw.Trim().ToLowerInvariant();
        s = Regex.Replace(s, @"[\s_]+", "-");
        s = Regex.Replace(s, @"[^a-z0-9-]", "");
        s = Regex.Replace(s, "-{2,}", "-").Trim('-');

        if (s.Length < MinLength)
            return Result<Slug>.Fail(new Error("slug.too_short",
                $"Slug must be at least {MinLength} latin characters after normalization."));
        if (s.Length > MaxLength)
            return Result<Slug>.Fail(new Error("slug.too_long", $"Slug must be at most {MaxLength} characters."));

        return Result<Slug>.Ok(new Slug(s));
    }

    public override string ToString() => Value;
}
