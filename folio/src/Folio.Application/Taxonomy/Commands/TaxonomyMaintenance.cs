using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Taxonomy;

// Keeping the shared vocabulary tidy: where an entry is used, folding a duplicate into the entry
// that should survive, and putting the practices in order in one call. Administrator-only, like
// the rest of the vocabulary - one instance, one list, and a merge reaches into every portfolio.

/// <summary>Where one technology, tool, tag or discipline is used.</summary>
public sealed record ListTaxonomyUsagesQuery(Guid ActorId, ReferencedResource Resource, Guid Id)
    : IQuery<IReadOnlyList<UsageDto>>;

/// <summary>
/// How many places hold each entry of one kind, every entry once: the number beside each row of
/// the vocabulary list, and the "unused" a tidy-up looks for.
/// </summary>
public sealed record CountTaxonomyUsagesQuery(Guid ActorId, ReferencedResource Resource)
    : IQuery<IReadOnlyList<UsageCountDto>>;

/// <summary>
/// Folds <paramref name="SourceId"/> into <paramref name="IntoId"/>: every holder is pointed at
/// the second, and the first is deleted. Both must be the same kind; the kind is the route's.
/// </summary>
public sealed record MergeTaxonomyCommand(Guid ActorId, ReferencedResource Resource, Guid SourceId, Guid IntoId)
    : ICommand<TaxonomyMergeDto>;

/// <summary>
/// The practices in the order given, first to last. Every discipline exactly once: a partial list
/// would leave the ones it omitted at orders that now collide with the ones it moved.
/// </summary>
public sealed record ReorderDisciplinesCommand(Guid ActorId, IReadOnlyList<Guid> Ids) : ICommand<bool>;

/// <summary>Looks an entry up in its own kind's repository, and removes it there.</summary>
public sealed class TaxonomyEntries
{
    private readonly ITechnologyRepository _technologies;
    private readonly IToolRepository _tools;
    private readonly ITagRepository _tags;
    private readonly IDisciplineRepository _disciplines;

    public TaxonomyEntries(
        ITechnologyRepository technologies, IToolRepository tools, ITagRepository tags,
        IDisciplineRepository disciplines)
    {
        _technologies = technologies;
        _tools = tools;
        _tags = tags;
        _disciplines = disciplines;
    }

    /// <summary>The entry, or null when there is none of this kind with that id.</summary>
    public async Task<object?> Find(ReferencedResource resource, Guid id, CancellationToken ct) => resource switch
    {
        ReferencedResource.Technology => await _technologies.GetById(new TechnologyId(id), ct),
        ReferencedResource.Tool => await _tools.GetById(new ToolId(id), ct),
        ReferencedResource.Tag => await _tags.GetById(new TagId(id), ct),
        ReferencedResource.Discipline => await _disciplines.GetById(new DisciplineId(id), ct),
        _ => null,
    };

    public void Remove(object entry)
    {
        switch (entry)
        {
            case Domain.Taxonomy.Technology t: _technologies.Remove(t); break;
            case Domain.Taxonomy.Tool t: _tools.Remove(t); break;
            case Domain.Taxonomy.Tag t: _tags.Remove(t); break;
            case Domain.Taxonomy.Discipline d: _disciplines.Remove(d); break;
        }
    }

    /// <summary>Every entry of one kind, by id.</summary>
    public async Task<IReadOnlyList<Guid>> Ids(ReferencedResource resource, CancellationToken ct) => resource switch
    {
        ReferencedResource.Technology => (await _technologies.List(ct)).Select(t => t.Id.Value).ToList(),
        ReferencedResource.Tool => (await _tools.List(ct)).Select(t => t.Id.Value).ToList(),
        ReferencedResource.Tag => (await _tags.List(ct)).Select(t => t.Id.Value).ToList(),
        ReferencedResource.Discipline => (await _disciplines.List(ct)).Select(d => d.Id.Value).ToList(),
        _ => Array.Empty<Guid>(),
    };

    public static Error NotFound(ReferencedResource resource) => resource switch
    {
        ReferencedResource.Technology => ApplicationErrors.TechnologyNotFound,
        ReferencedResource.Tool => ApplicationErrors.ToolNotFound,
        ReferencedResource.Tag => ApplicationErrors.TagNotFound,
        _ => ApplicationErrors.DisciplineNotFound,
    };
}

public sealed class ListTaxonomyUsagesHandler : IQueryHandler<ListTaxonomyUsagesQuery, IReadOnlyList<UsageDto>>
{
    private readonly IUserRepository _users;
    private readonly TaxonomyEntries _entries;
    private readonly IUsageReader _usages;

    public ListTaxonomyUsagesHandler(
        IUserRepository users, ITechnologyRepository technologies, IToolRepository tools,
        ITagRepository tags, IDisciplineRepository disciplines, IUsageReader usages)
    {
        _users = users;
        _entries = new TaxonomyEntries(technologies, tools, tags, disciplines);
        _usages = usages;
    }

    public async Task<Result<IReadOnlyList<UsageDto>>> Handle(ListTaxonomyUsagesQuery q, CancellationToken ct)
    {
        // The places span every portfolio on the instance, which is an administrator's view.
        var admin = await UserAccess.RequireActiveAdministrator(_users, q.ActorId, ct);
        if (admin.IsFailure) return Result<IReadOnlyList<UsageDto>>.Fail(admin.Error);

        if (await _entries.Find(q.Resource, q.Id, ct) is null)
            return Result<IReadOnlyList<UsageDto>>.Fail(TaxonomyEntries.NotFound(q.Resource));

        return Result<IReadOnlyList<UsageDto>>.Ok(await _usages.Find(q.Resource, q.Id, ct));
    }
}

public sealed class CountTaxonomyUsagesHandler : IQueryHandler<CountTaxonomyUsagesQuery, IReadOnlyList<UsageCountDto>>
{
    private readonly IUserRepository _users;
    private readonly TaxonomyEntries _entries;
    private readonly IUsageCounter _counter;

    public CountTaxonomyUsagesHandler(
        IUserRepository users, ITechnologyRepository technologies, IToolRepository tools,
        ITagRepository tags, IDisciplineRepository disciplines, IUsageCounter counter)
    {
        _users = users;
        _entries = new TaxonomyEntries(technologies, tools, tags, disciplines);
        _counter = counter;
    }

    public async Task<Result<IReadOnlyList<UsageCountDto>>> Handle(CountTaxonomyUsagesQuery q, CancellationToken ct)
    {
        // The same reach as the list behind each count: every portfolio on the instance.
        var admin = await UserAccess.RequireActiveAdministrator(_users, q.ActorId, ct);
        if (admin.IsFailure) return Result<IReadOnlyList<UsageCountDto>>.Fail(admin.Error);

        var ids = await _entries.Ids(q.Resource, ct);
        return Result<IReadOnlyList<UsageCountDto>>.Ok(await _counter.Count(q.Resource, ids.ToList(), ct));
    }
}

/// <summary>
/// Two entries that are one thing - "Unity" and "Unity3D", "VFX" and "Visual effects" - become
/// one, and nothing that named either loses its reference.
///
/// <para>Repointed first, deleted second, and saved once, inside the transaction the command
/// runs in: a merge that failed halfway would leave some pieces on each entry, which is the mess
/// it exists to clean up. Lists keep their order and lose the duplicate a merge can create - a
/// piece filed under both is filed under the survivor once. Every merged list goes through the
/// aggregate's own rules, so a merge cannot produce a list the editor would refuse.</para>
///
/// <para>Refused into itself (nothing to merge), and into an id that is not an entry of the same
/// kind: the route names the kind, so a tag's id given to the technologies route is simply not a
/// technology, and merging across kinds is not a thing a filter could make sense of.</para>
/// </summary>
public sealed class MergeTaxonomyHandler : ICommandHandler<MergeTaxonomyCommand, TaxonomyMergeDto>
{
    private readonly IUserRepository _users;
    private readonly TaxonomyEntries _entries;
    private readonly ITaxonomyMerger _merger;
    private readonly IUnitOfWork _uow;

    public MergeTaxonomyHandler(
        IUserRepository users, ITechnologyRepository technologies, IToolRepository tools,
        ITagRepository tags, IDisciplineRepository disciplines, ITaxonomyMerger merger, IUnitOfWork uow)
    {
        _users = users;
        _entries = new TaxonomyEntries(technologies, tools, tags, disciplines);
        _merger = merger;
        _uow = uow;
    }

    public async Task<Result<TaxonomyMergeDto>> Handle(MergeTaxonomyCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<TaxonomyMergeDto>.Fail(admin.Error);

        if (c.SourceId == c.IntoId)
            return Result<TaxonomyMergeDto>.Fail(new Error("taxonomy.merge_self",
                "An entry cannot be merged into itself; choose the entry it duplicates."));

        var source = await _entries.Find(c.Resource, c.SourceId, ct);
        if (source is null) return Result<TaxonomyMergeDto>.Fail(TaxonomyEntries.NotFound(c.Resource));

        if (await _entries.Find(c.Resource, c.IntoId, ct) is null)
            return Result<TaxonomyMergeDto>.Fail(new Error("taxonomy.merge_target_not_found",
                "There is no entry of the same kind to merge into; a technology merges into a technology, a tag into a tag."));

        var repointed = await _merger.Repoint(c.Resource, c.SourceId, c.IntoId, ct);
        if (repointed.IsFailure) return Result<TaxonomyMergeDto>.Fail(repointed.Error);

        // Saved before the source goes, so the projection tables are already pointing at the
        // survivor when the delete is written - the order the reference guard would ask for.
        await _uow.SaveChangesAsync(ct);

        _entries.Remove(source);
        await _uow.SaveChangesAsync(ct);

        return Result<TaxonomyMergeDto>.Ok(new TaxonomyMergeDto(c.IntoId, repointed.Value));
    }
}

public sealed class ReorderDisciplinesHandler : ICommandHandler<ReorderDisciplinesCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IDisciplineRepository _disciplines;
    private readonly IUnitOfWork _uow;

    public ReorderDisciplinesHandler(IUserRepository users, IDisciplineRepository disciplines, IUnitOfWork uow)
    {
        _users = users;
        _disciplines = disciplines;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(ReorderDisciplinesCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var all = await _disciplines.List(ct);
        var ids = c.Ids ?? Array.Empty<Guid>();

        if (ids.Count != all.Count || ids.Distinct().Count() != ids.Count
            || !all.All(d => ids.Contains(d.Id.Value)))
            return Result<bool>.Fail(new Error("taxonomy.order_set",
                "List every discipline exactly once, in the order they should appear."));

        // List() reads without tracking, so each one is loaded for the write.
        for (var i = 0; i < ids.Count; i++)
        {
            var discipline = await _disciplines.GetById(new DisciplineId(ids[i]), ct);
            if (discipline is null) return Result<bool>.Fail(ApplicationErrors.DisciplineNotFound);

            var moved = discipline.Rename(discipline.Name, discipline.Slug, i);
            if (moved.IsFailure) return Result<bool>.Fail(moved.Error);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed record ReorderTechnologiesCommand(Guid ActorId, IReadOnlyList<Guid> Ids) : ICommand<bool>;
public sealed record ReorderToolsCommand(Guid ActorId, IReadOnlyList<Guid> Ids) : ICommand<bool>;
public sealed record ReorderTagsCommand(Guid ActorId, IReadOnlyList<Guid> Ids) : ICommand<bool>;

/// <summary>
/// The rule the practices have, for the three lists that had none: every entry exactly once,
/// numbered from 0 in the order given. The owner arranges a list once; a new entry starts at 0
/// and sorts by name among its equals, so adding one never scrambles what was arranged.
/// </summary>
internal static class OrderSet
{
    public static Result Check(IReadOnlyList<Guid>? ids, IReadOnlyList<Guid> all, string kind)
    {
        ids ??= Array.Empty<Guid>();
        if (ids.Count != all.Count || ids.Distinct().Count() != ids.Count || !all.All(ids.Contains))
            return Result.Fail(new Error("taxonomy.order_set",
                $"List every {kind} exactly once, in the order they should appear."));
        return Result.Ok();
    }
}

public sealed class ReorderTechnologiesHandler : ICommandHandler<ReorderTechnologiesCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly ITechnologyRepository _entries;
    private readonly IUnitOfWork _uow;

    public ReorderTechnologiesHandler(IUserRepository users, ITechnologyRepository entries, IUnitOfWork uow)
    {
        _users = users;
        _entries = entries;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(ReorderTechnologiesCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var all = await _entries.List(ct);
        var check = OrderSet.Check(c.Ids, all.Select(t => t.Id.Value).ToList(), "technology");
        if (check.IsFailure) return Result<bool>.Fail(check.Error);

        // List() reads without tracking, so each one is loaded for the write.
        for (var i = 0; i < c.Ids.Count; i++)
        {
            var entry = await _entries.GetById(new TechnologyId(c.Ids[i]), ct);
            if (entry is null) return Result<bool>.Fail(ApplicationErrors.TechnologyNotFound);
            var moved = entry.Reorder(i);
            if (moved.IsFailure) return Result<bool>.Fail(moved.Error);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class ReorderToolsHandler : ICommandHandler<ReorderToolsCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IToolRepository _entries;
    private readonly IUnitOfWork _uow;

    public ReorderToolsHandler(IUserRepository users, IToolRepository entries, IUnitOfWork uow)
    {
        _users = users;
        _entries = entries;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(ReorderToolsCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var all = await _entries.List(ct);
        var check = OrderSet.Check(c.Ids, all.Select(t => t.Id.Value).ToList(), "tool");
        if (check.IsFailure) return Result<bool>.Fail(check.Error);

        // List() reads without tracking, so each one is loaded for the write.
        for (var i = 0; i < c.Ids.Count; i++)
        {
            var entry = await _entries.GetById(new ToolId(c.Ids[i]), ct);
            if (entry is null) return Result<bool>.Fail(ApplicationErrors.ToolNotFound);
            var moved = entry.Reorder(i);
            if (moved.IsFailure) return Result<bool>.Fail(moved.Error);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class ReorderTagsHandler : ICommandHandler<ReorderTagsCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly ITagRepository _entries;
    private readonly IUnitOfWork _uow;

    public ReorderTagsHandler(IUserRepository users, ITagRepository entries, IUnitOfWork uow)
    {
        _users = users;
        _entries = entries;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(ReorderTagsCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var all = await _entries.List(ct);
        var check = OrderSet.Check(c.Ids, all.Select(t => t.Id.Value).ToList(), "tag");
        if (check.IsFailure) return Result<bool>.Fail(check.Error);

        // List() reads without tracking, so each one is loaded for the write.
        for (var i = 0; i < c.Ids.Count; i++)
        {
            var entry = await _entries.GetById(new TagId(c.Ids[i]), ct);
            if (entry is null) return Result<bool>.Fail(ApplicationErrors.TagNotFound);
            var moved = entry.Reorder(i);
            if (moved.IsFailure) return Result<bool>.Fail(moved.Error);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

