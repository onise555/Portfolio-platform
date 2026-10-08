namespace Folio.Application.Contracts;

/// <summary><c>Icon</c> is the owner's key for the mark - "dotnet", "unity" - which the
/// renderer resolves; <c>WebsiteUrl</c> the technology's own site.</summary>
public sealed record TechnologyDto(
    Guid Id, string Name, string Category, string? Icon = null, string? WebsiteUrl = null,
    // The address segment the owner chose, which an edit has to send back.
    string? Slug = null,
    // The owner's order for the list; the server sorts by it, then by name.
    int Order = 0);

/// <summary>A field of practice: "Storyboard", "Shader Work", "Backend".</summary>
public sealed record DisciplineDto(Guid Id, string Name, string Slug, int Order);

public sealed record ToolDto(
    Guid Id, string Name, string Category,
    // The same three a technology says: the slug an edit sends back, the brand mark's key and
    // the tool's own site - set through /presentation and, until now, never read back.
    string? Slug = null, string? Icon = null, string? WebsiteUrl = null,
    int Order = 0);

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
