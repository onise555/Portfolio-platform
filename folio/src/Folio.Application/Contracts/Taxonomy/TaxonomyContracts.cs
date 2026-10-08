using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Application.Contracts;

/// <summary><c>Icon</c> is the owner's key for the mark - "dotnet", "unity" - which the
/// renderer resolves; <c>WebsiteUrl</c> the technology's own site.</summary>
public sealed record TechnologyDto(
    Guid Id, string Name, string Category, string? Icon = null, string? WebsiteUrl = null,
    // The address segment the owner chose, which an edit has to send back.
    string? Slug = null,
    // The owner's order for the list; the server sorts by it, then by name.
    int Order = 0,
    // The owner's own mark: the library image's id for the editor, its address for the page.
    Guid? MarkId = null, string? MarkUrl = null);

/// <summary>A field of practice: "Storyboard", "Shader Work", "Backend".</summary>
public sealed record DisciplineDto(Guid Id, string Name, string Slug, int Order);

public sealed record ToolDto(
    Guid Id, string Name, string Category,
    // The same three a technology says: the slug an edit sends back, the brand mark's key and
    // the tool's own site - set through /presentation and, until now, never read back.
    string? Slug = null, string? Icon = null, string? WebsiteUrl = null,
    int Order = 0,
    // The owner's own mark: the library image's id for the editor, its address for the page.
    Guid? MarkId = null, string? MarkUrl = null);

public sealed record TagDto(Guid Id, string Name, string Slug, int Order = 0);

/// <summary>
/// The whole vocabulary in one answer, for a visitor.
///
/// <para>Every public DTO carries its taxonomy as ids - <c>disciplineIds</c> on a skill,
/// <c>technologyIds</c> on a code facet, <c>toolIds</c> on a film, <c>tagIds</c> on a work item -
/// and the four lists that name those ids were owner-only. So a visitor could be sent a case
/// study and never be told it was built in Unity, could be offered a lens and never see it
/// called "Game", could be given a filter chip with a GUID on it. One route, one request, four
/// lists: names are the contract, not the data.</para>
/// </summary>
public sealed record VocabularyDto(
    IReadOnlyList<DisciplineDto> Disciplines,
    IReadOnlyList<TechnologyDto> Technologies,
    IReadOnlyList<ToolDto> Tools,
    IReadOnlyList<TagDto> Tags);

/// <summary>
/// Every enum the domain declares, keyed by its name, values in declaration order; the
/// languages a translation may be written in, and the one a portfolio is written in by default.
/// </summary>
public sealed record EnumsDto(
    IReadOnlyDictionary<string, IReadOnlyList<string>> Enums,
    IReadOnlyList<string> Languages,
    string DefaultLanguage);

/// <summary>
/// Fills in the address of each entry's own mark, in one read of the library for the whole list.
/// The projection carries the id (a fact about the entry); the address is a fact about the
/// asset, and only the library knows it.
/// </summary>
public static class TaxonomyMarks
{
    public static async Task<IReadOnlyList<TechnologyDto>> WithUrls(
        IMediaAssetRepository media, IReadOnlyList<TechnologyDto> items, CancellationToken ct)
    {
        var urls = await Urls(media, items.Where(t => t.MarkId is not null).Select(t => t.MarkId!.Value), ct);
        return items.Select(t => t.MarkId is { } id && urls.TryGetValue(id, out var url) ? t with { MarkUrl = url } : t).ToList();
    }

    public static async Task<IReadOnlyList<ToolDto>> WithUrls(
        IMediaAssetRepository media, IReadOnlyList<ToolDto> items, CancellationToken ct)
    {
        var urls = await Urls(media, items.Where(t => t.MarkId is not null).Select(t => t.MarkId!.Value), ct);
        return items.Select(t => t.MarkId is { } id && urls.TryGetValue(id, out var url) ? t with { MarkUrl = url } : t).ToList();
    }

    private static async Task<Dictionary<Guid, string>> Urls(IMediaAssetRepository media, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().Select(id => new MediaId(id)).ToList();
        if (wanted.Count == 0) return new Dictionary<Guid, string>();
        var assets = await media.GetByIds(wanted, ct);
        return assets.ToDictionary(a => a.Id.Value, a => MediaRefs.From(a).Url);
    }
}

