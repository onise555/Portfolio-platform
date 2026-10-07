using Folio.Domain.Common;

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
    public bool IsDefault { get; }

    public static Result<Profession> Create(
        Slug slug, string title, string? headline, IReadOnlyList<DisciplineId> disciplines, bool isDefault)
    {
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
        return Result<Profession>.Ok(new Profession(slug, title.Trim(), trimmedHeadline, disciplines.ToList(), isDefault));
    }

    /// <summary>The same profession, marked default (or not). Used when the list is normalised.</summary>
    public Profession AsDefault(bool isDefault) => new(Slug, Title, Headline, Disciplines, isDefault);
}
