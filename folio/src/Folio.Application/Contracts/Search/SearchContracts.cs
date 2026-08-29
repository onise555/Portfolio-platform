namespace Folio.Application.Contracts;

public sealed record SearchHitDto(string Kind, Guid Id, string Title, string Snippet, string Path);
