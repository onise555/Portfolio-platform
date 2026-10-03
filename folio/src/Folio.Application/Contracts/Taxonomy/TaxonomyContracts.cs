namespace Folio.Application.Contracts;

/// <summary><c>Icon</c> is the owner's key for the mark - "dotnet", "unity" - which the
/// renderer resolves; <c>WebsiteUrl</c> the technology's own site.</summary>
public sealed record TechnologyDto(Guid Id, string Name, string Category, string? Icon = null, string? WebsiteUrl = null);

/// <summary>A field of practice: "Storyboard", "Shader Work", "Backend".</summary>
public sealed record DisciplineDto(Guid Id, string Name, string Slug, int Order);

public sealed record ToolDto(Guid Id, string Name, string Category);

public sealed record TagDto(Guid Id, string Name, string Slug);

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
