namespace Folio.Application.Abstractions;

/// <summary>
/// Answers "is anything still pointing at this?" before a delete.
///
/// <para>Aggregates reference each other by identity, which is correct DDD and means the database
/// has no foreign keys to enforce this — so the check has to be explicit. Without it, deleting a
/// technology leaves skills pointing at nothing and the page renders a blank chip: a corruption
/// that surfaces far from its cause.</para>
/// </summary>
public interface IReferenceGuard
{
    Task<int> CountUsages(ReferencedResource resource, Guid id, CancellationToken ct);
}

public enum ReferencedResource
{
    Media,
    Technology,
    Tool,
    Discipline,
    Tag
}
