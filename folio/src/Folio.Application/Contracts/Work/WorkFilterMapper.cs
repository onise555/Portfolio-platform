using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Contracts;

/// <summary>
/// Builds a <see cref="WorkFilter"/> from what a caller can actually send.
///
/// <para>Two inbound shapes, because there are two callers. A stored section sends a structured
/// filter; a list endpoint sends query-string text, where <c>?facets=game,sequence</c> is what a
/// link in a page can carry and a nested object is not.</para>
/// </summary>
public static class WorkFilterMapper
{
    public static Result<WorkFilter> ToDomain(WorkFilterDto? dto)
    {
        if (dto is null) return Result<WorkFilter>.Ok(WorkFilter.All);

        var facets = Facets(dto.Facets);
        if (facets.IsFailure) return Result<WorkFilter>.Fail(facets.Error);

        return WorkFilter.Create(
            facets.Value,
            (dto.DisciplineIds ?? Array.Empty<Guid>()).Select(g => new DisciplineId(g)).ToList(),
            (dto.TagIds ?? Array.Empty<Guid>()).Select(g => new TagId(g)).ToList());
    }

    /// <summary>
    /// From query-string text. Absent and empty both mean unfiltered: a link that carries
    /// <c>?facets=</c> because a checkbox was cleared should show everything, not nothing.
    /// </summary>
    public static Result<WorkFilter> FromQuery(string? facets, string? disciplineIds, string? tagIds)
    {
        var parsedFacets = Facets(Split(facets));
        if (parsedFacets.IsFailure) return Result<WorkFilter>.Fail(parsedFacets.Error);

        var disciplines = Guids(Split(disciplineIds), "filter.discipline");
        if (disciplines.IsFailure) return Result<WorkFilter>.Fail(disciplines.Error);

        var tags = Guids(Split(tagIds), "filter.tag");
        if (tags.IsFailure) return Result<WorkFilter>.Fail(tags.Error);

        return WorkFilter.Create(
            parsedFacets.Value,
            disciplines.Value.Select(g => new DisciplineId(g)).ToList(),
            tags.Value.Select(g => new TagId(g)).ToList());
    }

    public static WorkFilterDto FromDomain(WorkFilter filter) =>
        new(filter.Facets.Select(f => f.ToString()).ToList(),
            filter.Disciplines.Select(d => d.Value).ToList(),
            filter.Tags.Select(t => t.Value).ToList());

    private static IReadOnlyList<string> Split(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? Array.Empty<string>()
            : raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static Result<List<FacetKind>> Facets(IReadOnlyList<string>? values)
    {
        var kinds = new List<FacetKind>();

        foreach (var value in values ?? Array.Empty<string>())
        {
            var kind = Mapping.ToEnum<FacetKind>(value, "filter.facet");
            if (kind.IsFailure) return Result<List<FacetKind>>.Fail(kind.Error);
            kinds.Add(kind.Value);
        }

        return Result<List<FacetKind>>.Ok(kinds);
    }

    private static Result<List<Guid>> Guids(IReadOnlyList<string> values, string errorCode)
    {
        var ids = new List<Guid>();

        foreach (var value in values)
        {
            if (!Guid.TryParse(value, out var id))
                return Result<List<Guid>>.Fail(new Error(errorCode, $"'{value}' is not an id; send ids as GUIDs, separated by commas."));
            ids.Add(id);
        }

        return Result<List<Guid>>.Ok(ids);
    }
}
