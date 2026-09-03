namespace Folio.Application.Contracts;

/// <summary>
/// One proof inside a throughline: the work, the discipline it is being read as here, what it
/// proves, and optionally the exact block in the case study that supports it.
/// </summary>
public sealed record ThreadEvidenceDto(Guid WorkItemId, Guid DisciplineId, string Note, Guid? AnchorBlockId);

public sealed record ThreadDto(
    Guid Id, string Slug, string Title, string Claim, int Order,
    IReadOnlyList<ThreadEvidenceDto> Evidence);
