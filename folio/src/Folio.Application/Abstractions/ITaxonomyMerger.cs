using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>
/// Points every holder of one taxonomy entry at another, ahead of the first being deleted.
///
/// <para>The holders are five aggregates and a dozen fields - pieces, their facets, the
/// portfolio's skills, sections, jobs, degrees, certificates and faces, throughlines and share
/// links - the same places <see cref="IReferenceGuard"/> counts. Each change goes through the
/// aggregate's own method, so the merged list obeys the rules a hand-edited one would. Nothing is
/// saved here: the use case saves once, which is what makes the merge one transaction.</para>
/// </summary>
public interface ITaxonomyMerger
{
    /// <summary>How many holders changed, or the first rule a merged list broke.</summary>
    Task<Result<int>> Repoint(ReferencedResource resource, Guid from, Guid into, CancellationToken ct);
}
