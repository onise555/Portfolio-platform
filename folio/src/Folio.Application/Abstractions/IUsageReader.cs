using Folio.Application.Contracts;

namespace Folio.Application.Abstractions;

/// <summary>
/// Where something is used: the places behind the number a refused delete answers with.
///
/// <para><see cref="IReferenceGuard"/> counts, because a delete only needs to know whether. A
/// person told "still used in 4 places" needs to know which four, and with nothing to say so the
/// only way to find them was to open every piece. This lists them - kind, id, a title a person
/// recognises and which field holds the reference - from the same sites the guard counts.</para>
/// </summary>
public interface IUsageReader
{
    Task<IReadOnlyList<UsageDto>> Find(ReferencedResource resource, Guid id, CancellationToken ct);
}
