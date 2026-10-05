namespace Folio.Application.Contracts;

/// <summary>
/// One proof inside a throughline: the work, the discipline it is being read as here, what it
/// proves, and optionally the exact block in the case study that supports it.
/// </summary>
public sealed record ThreadEvidenceDto(
    Guid WorkItemId, Guid DisciplineId, string Note, Guid? AnchorBlockId,
    // The work the evidence points at, as a card: title, slug, cover, facets. Filled on the
    // public read only - a throughline is a row of cards with a note under each, and a visitor
    // was being handed four GUIDs per card. Null on the owner's reads and ignored on writes,
    // where the id is the whole message.
    WorkItemSummaryDto? Work = null);

public sealed record ThreadDto(
    Guid Id, string Slug, string Title, string Claim, int Order,
    IReadOnlyList<ThreadEvidenceDto> Evidence,
    // The language the title and claim are in: the portfolio's own, or the translation asked for.
    string? Language = null,
    // Every language the throughline has a translation in - its hreflang alternates.
    IReadOnlyList<string>? Translations = null);
