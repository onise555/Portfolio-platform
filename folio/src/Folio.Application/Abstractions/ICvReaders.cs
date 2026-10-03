using Folio.Application.Contracts;

namespace Folio.Application.Abstractions;

/// <summary>The words in a document. Null when the bytes are not a document this system reads.</summary>
public interface IDocumentTextExtractor
{
    Task<string?> ExtractText(Stream document, CancellationToken ct);
}

/// <summary>
/// A model reading a CV into the profile's shapes (SPEC §3.5). Null when it cannot - no model,
/// a failed call, an answer that did not parse - and the rule-based reading stands in, which is
/// SPEC §9's rule for every AI dependency: plainer, never broken.
/// </summary>
public interface ICvParser
{
    bool IsAvailable { get; }

    Task<CvImportDraftDto?> Parse(string text, CancellationToken ct);
}
