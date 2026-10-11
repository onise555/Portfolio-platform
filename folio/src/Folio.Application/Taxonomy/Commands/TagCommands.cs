using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Taxonomy;

public sealed record CreateTagCommand(Guid ActorId, string Name, string? Slug) : ICommand<Guid>;
public sealed record UpdateTagCommand(Guid ActorId, Guid TagId, string Name, string? Slug, int? Order = null) : ICommand<bool>;
public sealed record DeleteTagCommand(Guid ActorId, Guid TagId) : ICommand<bool>;

public sealed class CreateTagHandler : ICommandHandler<CreateTagCommand, Guid>
{
    private readonly ITagRepository _tags;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public CreateTagHandler(ITagRepository tags, IUserRepository users, IUnitOfWork uow)
    {
        _tags = tags;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateTagCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<Guid>.Fail(admin.Error);

        var tag = Tag.Create(c.Name, c.Slug);
        if (tag.IsFailure) return Result<Guid>.Fail(tag.Error);

        if (await _tags.SlugExists(tag.Value.Slug.Value, ct))
            return Result<Guid>.Fail(ApplicationErrors.TaxonomyNameTaken);

        _tags.Add(tag.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(tag.Value.Id.Value);
    }
}

public sealed class UpdateTagHandler : ICommandHandler<UpdateTagCommand, bool>
{
    private readonly ITagRepository _tags;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public UpdateTagHandler(ITagRepository tags, IUserRepository users, IUnitOfWork uow)
    {
        _tags = tags;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateTagCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var tag = await _tags.GetById(new TagId(c.TagId), ct);
        if (tag is null) return Result<bool>.Fail(ApplicationErrors.TagNotFound);

        var renamed = tag.Rename(c.Name, c.Slug);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        if (c.Order is { } order)
        {
            var moved = tag.Reorder(order);
            if (moved.IsFailure) return Result<bool>.Fail(moved.Error);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DeleteTagHandler : ICommandHandler<DeleteTagCommand, bool>
{
    private readonly ITagRepository _tags;
    private readonly IUserRepository _users;
    private readonly IReferenceGuard _guard;
    private readonly IUnitOfWork _uow;

    public DeleteTagHandler(ITagRepository tags, IUserRepository users, IReferenceGuard guard, IUnitOfWork uow)
    {
        _tags = tags;
        _users = users;
        _guard = guard;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteTagCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var tag = await _tags.GetById(new TagId(c.TagId), ct);
        if (tag is null) return Result<bool>.Fail(ApplicationErrors.TagNotFound);

        var usages = await _guard.CountUsages(ReferencedResource.Tag, c.TagId, ct);
        if (usages > 0) return Result<bool>.Fail(ApplicationErrors.InUse("tag.in_use", usages));

        _tags.Remove(tag);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed record ListTagsQuery : IQuery<IReadOnlyList<TagDto>>;

/// <summary>Public: the work list renders tag filters from this.</summary>
public sealed class ListTagsHandler : IQueryHandler<ListTagsQuery, IReadOnlyList<TagDto>>
{
    private readonly ITagRepository _tags;

    public ListTagsHandler(ITagRepository tags) => _tags = tags;

    public async Task<Result<IReadOnlyList<TagDto>>> Handle(ListTagsQuery q, CancellationToken ct)
    {
        var all = await _tags.List(ct);
        return Result<IReadOnlyList<TagDto>>.Ok(
            all.Select(t => new TagDto(t.Id.Value, t.Name, t.Slug.Value, t.Order)).OrderBy(t => t.Order).ThenBy(t => t.Name).ToList());
    }
}
