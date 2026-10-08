using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Taxonomy;

public sealed record GetVocabularyQuery : IQuery<VocabularyDto>;

/// <summary>
/// The four taxonomy lists, ordered the way their own list handlers order them: disciplines by
/// the Order the owner set, the rest by name. Composed here rather than by four calls from the
/// client so the page that needs a name has it on the first paint.
/// </summary>
public sealed class GetVocabularyHandler : IQueryHandler<GetVocabularyQuery, VocabularyDto>
{
    private readonly IDisciplineRepository _disciplines;
    private readonly ITechnologyRepository _technologies;
    private readonly IToolRepository _tools;
    private readonly ITagRepository _tags;
    private readonly IMediaAssetRepository _media;

    public GetVocabularyHandler(
        IDisciplineRepository disciplines, ITechnologyRepository technologies,
        IToolRepository tools, ITagRepository tags, IMediaAssetRepository media)
    {
        _media = media;
        _disciplines = disciplines;
        _technologies = technologies;
        _tools = tools;
        _tags = tags;
    }

    public async Task<Result<VocabularyDto>> Handle(GetVocabularyQuery q, CancellationToken ct)
    {
        var disciplines = await _disciplines.List(ct);
        var technologies = await _technologies.List(ct);
        var tools = await _tools.List(ct);
        var tags = await _tags.List(ct);

        return Result<VocabularyDto>.Ok(new VocabularyDto(
            disciplines
                .OrderBy(d => d.Order).ThenBy(d => d.Name, StringComparer.Ordinal)
                .Select(d => new DisciplineDto(d.Id.Value, d.Name, d.Slug.Value, d.Order))
                .ToList(),
            // The owner's order first, then the name: an unordered list reads alphabetically.
            await TaxonomyMarks.WithUrls(_media, technologies.Select(EngagementProjection.ToDto).OrderBy(t => t.Order).ThenBy(t => t.Name, StringComparer.Ordinal).ToList(), ct),
            await TaxonomyMarks.WithUrls(_media, tools.Select(EngagementProjection.ToDto).OrderBy(t => t.Order).ThenBy(t => t.Name, StringComparer.Ordinal).ToList(), ct),
            tags.Select(t => new TagDto(t.Id.Value, t.Name, t.Slug.Value, t.Order)).OrderBy(t => t.Order).ThenBy(t => t.Name, StringComparer.Ordinal).ToList()));
    }
}
