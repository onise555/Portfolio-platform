using Folio.Domain.Common;
using Folio.Domain.Work.Facets;

namespace Folio.Domain.Work;

/// <summary>
/// What a section of a portfolio shows.
///
/// <para>This replaces <c>WorkKindFilter</c>, which offered four choices - all, software, media,
/// design - because an item could only ever be one thing. Facets ended that: an item can be code
/// and a game at once, and it is filed under a discipline separately from what it contains. A
/// filter over one enum cannot express "the games work", let alone "the games work tagged
/// gameplay".</para>
///
/// <para>Within a dimension the terms are alternatives; across dimensions they narrow. Facets
/// [Game, Sequence] means either; adding disciplines [games] means either of those facets AND
/// filed under games. That is the reading a person expects from a set of checkboxes, and it is
/// the only reading under which an empty filter sensibly means everything.</para>
/// </summary>
public sealed record WorkFilter
{
    public const int MaxTerms = 12;

    /// <summary>No term in any dimension, so nothing is excluded.</summary>
    public static readonly WorkFilter All = new(
        Array.Empty<FacetKind>(), Array.Empty<DisciplineId>(), Array.Empty<TagId>());

    private WorkFilter(
        IReadOnlyList<FacetKind> facets,
        IReadOnlyList<DisciplineId> disciplines,
        IReadOnlyList<TagId> tags)
    {
        Facets = facets;
        Disciplines = disciplines;
        Tags = tags;
    }

    public IReadOnlyList<FacetKind> Facets { get; }
    public IReadOnlyList<DisciplineId> Disciplines { get; private init; }

    /// <summary>The same entry with one discipline swapped for another, for a taxonomy merge.</summary>
    public WorkFilter WithDiscipline(DisciplineId from, DisciplineId into) =>
        Disciplines.Contains(from) ? this with { Disciplines = Repoint.Ids(Disciplines, from, into) } : this;

    public IReadOnlyList<TagId> Tags { get; private init; }

    /// <summary>The same filter with one tag swapped for another, for a taxonomy merge.</summary>
    public WorkFilter WithTag(TagId from, TagId into) =>
        Tags.Contains(from) ? this with { Tags = Repoint.Ids(Tags, from, into) } : this;


    public bool IsUnfiltered => Facets.Count == 0 && Disciplines.Count == 0 && Tags.Count == 0;

    public static Result<WorkFilter> Create(
        IReadOnlyList<FacetKind>? facets = null,
        IReadOnlyList<DisciplineId>? disciplines = null,
        IReadOnlyList<TagId>? tags = null)
    {
        var facetTerms = facets ?? Array.Empty<FacetKind>();
        var disciplineTerms = disciplines ?? Array.Empty<DisciplineId>();
        var tagTerms = tags ?? Array.Empty<TagId>();

        // A repeated term is not wrong so much as meaningless - it narrows nothing - and it is
        // almost always a sign that a list was built twice.
        if (facetTerms.Distinct().Count() != facetTerms.Count)
            return Fail("filter.facets_duplicate", "Facet terms must be unique.");
        if (disciplineTerms.Distinct().Count() != disciplineTerms.Count)
            return Fail("filter.disciplines_duplicate", "Discipline terms must be unique.");
        if (tagTerms.Distinct().Count() != tagTerms.Count)
            return Fail("filter.tags_duplicate", "Tag terms must be unique.");

        if (facetTerms.Count > MaxTerms || disciplineTerms.Count > MaxTerms || tagTerms.Count > MaxTerms)
            return Fail("filter.too_many", $"A filter takes at most {MaxTerms} terms per dimension.");

        return Result<WorkFilter>.Ok(new WorkFilter(
            facetTerms.ToList(), disciplineTerms.ToList(), tagTerms.ToList()));
    }

    /// <summary>
    /// Whether one item belongs in this section. The database answers the same question through
    /// the projection tables; this exists for the cases already holding the items in memory, and
    /// the two must agree - which is why the semantics are stated here rather than implied by a
    /// query somewhere.
    /// </summary>
    public bool Matches(WorkItem item) =>
        (Facets.Count == 0 || Facets.Any(item.Has))
        && (Disciplines.Count == 0 || Disciplines.Any(item.Disciplines.Contains))
        && (Tags.Count == 0 || Tags.Any(item.Tags.Contains));

    private static Result<WorkFilter> Fail(string code, string message) =>
        Result<WorkFilter>.Fail(new Error(code, message));
}
