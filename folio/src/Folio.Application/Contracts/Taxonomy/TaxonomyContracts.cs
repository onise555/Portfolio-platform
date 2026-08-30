namespace Folio.Application.Contracts;

public sealed record TechnologyDto(Guid Id, string Name, string Category);

/// <summary>A field of practice: "Storyboard", "Shader Work", "Backend".</summary>
public sealed record DisciplineDto(Guid Id, string Name, string Slug, int Order);

public sealed record ToolDto(Guid Id, string Name, string Category);

public sealed record TagDto(Guid Id, string Name, string Slug);
