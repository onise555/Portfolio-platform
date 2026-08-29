using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Abstractions;

public interface ITagRepository
{
    Task<Tag?> GetById(TagId id, CancellationToken ct);
    Task<IReadOnlyList<Tag>> GetByIds(IReadOnlyList<TagId> ids, CancellationToken ct);
    Task<IReadOnlyList<Tag>> List(CancellationToken ct);
    Task<bool> SlugExists(string slug, CancellationToken ct);
    void Add(Tag tag);
    void Remove(Tag tag);
}
