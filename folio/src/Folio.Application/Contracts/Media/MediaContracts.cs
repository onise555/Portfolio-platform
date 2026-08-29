namespace Folio.Application.Contracts;

public sealed record MediaAssetDto(
    Guid Id, string Kind, string StorageKey, string? AltText, int? Width, int? Height);
