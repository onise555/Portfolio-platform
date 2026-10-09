using Folio.Domain.Common;
using Folio.Domain.Sharing;

namespace Folio.Domain.Portfolios;

/// <summary>
/// One way the owner presents themself: a title, a line under it, and the disciplines that
/// version of the portfolio shows. "Fullstack developer" is Backend and Frontend; "Game
/// developer with a backend background" is Game first, then Backend; "Everything" is all four.
///
/// <para>This is the thesis the platform exists for - one portfolio that becomes a different
/// portfolio for a different reader - as data rather than as a share link's private filter.
/// Every skill, role, degree, certificate and piece of work already carries
/// <c>DisciplineIds</c>; a profession is the named set that decides which of them a visitor
/// sees, and in what order the disciplines lead. The default one is what Home shows to a
/// visitor who has chosen nothing.</para>
///
/// <para>The disciplines are ordered on purpose: the first is the one the profession is named
/// for and the one whose work leads; the rest are "also".</para>
/// </summary>
public sealed record Profession
{
    public const int MaxTitle = 60;
    public const int MaxHeadline = 160;
    public const int MaxDisciplines = 8;
    public const int MaxShortLabel = 16;
    public const int MaxBio = 2000;

    private Profession(Slug slug, string title, string? headline, IReadOnlyList<DisciplineId> disciplines, bool isDefault)
    {
        Slug = slug;
        Title = title;
        Headline = headline;
        Disciplines = disciplines;
        IsDefault = isDefault;
    }

    /// <summary>How a link names it: <c>?as=fullstack</c>.</summary>
    public Slug Slug { get; }

    /// <summary>"Fullstack developer" - what stands beside the name.</summary>
    public string Title { get; }

    /// <summary>The line under the title, in this profession's words. Falls back to the profile's headline.</summary>
    public string? Headline { get; }

    /// <summary>The disciplines this version shows, the leading one first.</summary>
    public IReadOnlyList<DisciplineId> Disciplines { get; private init; }

    /// <summary>The same entry with one discipline swapped for another, for a taxonomy merge.</summary>
    public Profession WithDiscipline(DisciplineId from, DisciplineId into) =>
        Disciplines.Contains(from) ? this with { Disciplines = Repoint.Ids(Disciplines, from, into) } : this;


    /// <summary>What Home shows to a visitor who has chosen nothing. Exactly one per portfolio.</summary>
    public bool IsDefault { get; private init; }

    /// <summary>
    /// What the header's face switch says when the title will not fit - "Backend", "Film" - at
    /// most sixteen characters. Null means the switch shortens the title itself.
    /// </summary>
    public string? ShortLabel { get; private init; }

    /// <summary>
    /// The audience this face speaks to: Recruiter, Engineer or Client. Said by the owner, so the
    /// site stops guessing "is this the engineering face" from words in the title. Null is a face
    /// that speaks to everybody.
    /// </summary>
    public AudienceLens? Lens { get; private init; }

    /// <summary>
    /// What About says when this face is chosen - the bio in this profession's words. Null keeps
    /// the profile's bio, so a face nobody wrote for still has the page it always had.
    /// </summary>
    public string? Bio { get; private init; }

    public static Result<Profession> Create(
        Slug slug, string title, string? headline, IReadOnlyList<DisciplineId> disciplines, bool isDefault,
        string? shortLabel = null, AudienceLens? lens = null, string? bio = null)
    {
        if (bio is not null && bio.Trim().Length > MaxBio)
            return Result<Profession>.Fail(new Error("profession.bio", $"A face's bio is at most {MaxBio} characters."));

        var label = string.IsNullOrWhiteSpace(shortLabel) ? null : shortLabel.Trim();
        if (label is { Length: > MaxShortLabel })
            return Result<Profession>.Fail(new Error("profession.short_label",
                $"A short label is at most {MaxShortLabel} characters."));

        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxTitle)
            return Result<Profession>.Fail(new Error("profession.title", $"A profession needs a title (max {MaxTitle} chars)."));

        if (headline is not null && headline.Trim().Length > MaxHeadline)
            return Result<Profession>.Fail(new Error("profession.headline", $"The headline is at most {MaxHeadline} chars."));

        if (disciplines.Count == 0)
            return Result<Profession>.Fail(new Error("profession.disciplines", "A profession shows at least one discipline."));

        if (disciplines.Count > MaxDisciplines)
            return Result<Profession>.Fail(new Error("profession.disciplines", $"A profession shows at most {MaxDisciplines} disciplines."));

        if (disciplines.Distinct().Count() != disciplines.Count)
            return Result<Profession>.Fail(new Error("profession.disciplines_duplicate", "A discipline is listed once per profession."));

        var trimmedHeadline = string.IsNullOrWhiteSpace(headline) ? null : headline.Trim();
        // None is "no audience named", which is what null already says; one way to say it.
        return Result<Profession>.Ok(new Profession(slug, title.Trim(), trimmedHeadline, disciplines.ToList(), isDefault)
        {
            ShortLabel = label,
            Lens = lens is AudienceLens.None ? null : lens,
            Bio = string.IsNullOrWhiteSpace(bio) ? null : bio.Trim(),
        });
    }

    /// <summary>The same profession, marked default (or not). Used when the list is normalised.</summary>
    public Profession AsDefault(bool isDefault) => this with { IsDefault = isDefault };
}
