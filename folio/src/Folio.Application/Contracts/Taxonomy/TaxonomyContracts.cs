namespace Folio.Application.Contracts;

public sealed record TechnologyDto(Guid Id, string Name, string Category);

public sealed record ToolDto(Guid Id, string Name, string Category);

public sealed record TagDto(Guid Id, string Name, string Slug);
