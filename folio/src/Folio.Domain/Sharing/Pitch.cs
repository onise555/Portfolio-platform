using Folio.Domain.Common;

namespace Folio.Domain.Sharing;

/// <summary>
/// Who the owner is, for the person this link was sent to.
///
/// <para>A share link could already choose the work, the order, the sections and the skills, and
/// then answered with one headline and one bio for everybody. That is the half of a portfolio a
/// reader meets first and the half that was still addressed to nobody in particular: someone
/// presenting backend work, game work and film work had to write a sentence that covered all
/// three, which is a sentence that argues for none of them. The filter could hide the film and
/// the headline above it still said the person makes films.</para>
///
/// <para>Two fields, both optional, because a link may want to re-say only one of them - a
/// different headline over the same bio is the common case. Null anywhere means "use the
/// portfolio's own", so a link that says nothing presents the person exactly as the public page
/// does, which is what every link created before this existed still means.</para>
///
/// <para>The same limits as <see cref="Portfolios.Profile"/>, deliberately. These strings land in
/// the same places on the page, and a link that could hold a longer bio than the profile it
/// stands in for would produce a layout the owner has never seen.</para>
/// </summary>
public sealed record Pitch
{
    public const int MaxHeadline = 120;
    public const int MaxBio = 2000;

    /// <summary>Says nothing, so the portfolio speaks for itself.</summary>
    public static readonly Pitch None = new(null, null);

    private Pitch(string? headline, string? bio)
    {
        Headline = headline;
        Bio = bio;
    }

    public string? Headline { get; }
    public string? Bio { get; }

    /// <summary>Whether this changes anything at all. A pitch that re-says neither field is
    /// stored as <see cref="None"/> rather than as two nulls wearing a wrapper.</summary>
    public bool IsSilent => Headline is null && Bio is null;

    public static Result<Pitch> Create(string? headline = null, string? bio = null)
    {
        // Trimmed before measuring, and whitespace counts as absent. An editor that sends an
        // empty box for a field the owner did not fill in must mean "unchanged" rather than
        // "blank", or clearing the box would be the one way to give somebody a portfolio with
        // no headline at all.
        var trimmedHeadline = string.IsNullOrWhiteSpace(headline) ? null : headline.Trim();
        var trimmedBio = string.IsNullOrWhiteSpace(bio) ? null : bio.Trim();

        if (trimmedHeadline is { Length: > MaxHeadline })
            return Result<Pitch>.Fail(new Error("pitch.headline",
                $"Headline exceeds {MaxHeadline} characters."));

        if (trimmedBio is { Length: > MaxBio })
            return Result<Pitch>.Fail(new Error("pitch.bio", $"Bio exceeds {MaxBio} characters."));

        return Result<Pitch>.Ok(new Pitch(trimmedHeadline, trimmedBio));
    }
}
