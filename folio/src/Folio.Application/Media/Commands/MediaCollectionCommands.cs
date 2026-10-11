using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Media;

// The owner's filing of their own library. Not what a page renders - that is what facets are for -
// but what makes hundreds of panels findable in an admin.

public sealed record ListMediaCollectionsQuery(Guid ActorId) : IQuery<IReadOnlyList<MediaCollectionDto>>;

public sealed record CreateMediaCollectionCommand(
    Guid ActorId, string Name, string Kind, Guid? WorkItemId) : ICommand<Guid>;

public sealed record RenameMediaCollectionCommand(
    Guid ActorId, Guid CollectionId, string Name) : ICommand<bool>;

public sealed record ReplaceCollectionItemsCommand(
    Guid ActorId, Guid CollectionId, IReadOnlyList<Guid> MediaIds) : ICommand<int>;

public sealed record DeleteMediaCollectionCommand(Guid ActorId, Guid CollectionId) : ICommand<bool>;

public sealed class ListMediaCollectionsHandler
    : IQueryHandler<ListMediaCollectionsQuery, IReadOnlyList<MediaCollectionDto>>
{
    private readonly IMediaCollectionRepository _collections;
    private readonly IUserRepository _users;

    public ListMediaCollectionsHandler(IMediaCollectionRepository collections, IUserRepository users)
    {
        _collections = collections;
        _users = users;
    }

    public async Task<Result<IReadOnlyList<MediaCollectionDto>>> Handle(
        ListMediaCollectionsQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveOwner(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<IReadOnlyList<MediaCollectionDto>>.Fail(actor.Error);

        var all = await _collections.ListByOwner(actor.Value.Id, ct);

        return Result<IReadOnlyList<MediaCollectionDto>>.Ok(all
            .OrderBy(c => c.Kind)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(MediaCollectionMapper.FromDomain)
            .ToList());
    }
}

public sealed class CreateMediaCollectionHandler : ICommandHandler<CreateMediaCollectionCommand, Guid>
{
    private readonly IMediaCollectionRepository _collections;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public CreateMediaCollectionHandler(
        IMediaCollectionRepository collections, IUserRepository users, IUnitOfWork uow)
    {
        _collections = collections;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateMediaCollectionCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveOwner(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<Guid>.Fail(actor.Error);

        var kind = Mapping.ToEnum<MediaCollectionKind>(c.Kind, "collection.kind");
        if (kind.IsFailure) return Result<Guid>.Fail(kind.Error);

        var collection = MediaCollection.Create(actor.Value.Id, c.Name, kind.Value,
            c.WorkItemId is null ? null : new WorkItemId(c.WorkItemId.Value));
        if (collection.IsFailure) return Result<Guid>.Fail(collection.Error);

        _collections.Add(collection.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(collection.Value.Id.Value);
    }
}

public sealed class RenameMediaCollectionHandler : ICommandHandler<RenameMediaCollectionCommand, bool>
{
    private readonly IMediaCollectionRepository _collections;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public RenameMediaCollectionHandler(
        IMediaCollectionRepository collections, IUserRepository users, IUnitOfWork uow)
    {
        _collections = collections;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RenameMediaCollectionCommand c, CancellationToken ct)
    {
        var collection = await CollectionAccess.ForOwner(_collections, _users, c.CollectionId, c.ActorId, ct);
        if (collection.IsFailure) return Result<bool>.Fail(collection.Error);

        var renamed = collection.Value.Rename(c.Name);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class ReplaceCollectionItemsHandler : ICommandHandler<ReplaceCollectionItemsCommand, int>
{
    private readonly IMediaCollectionRepository _collections;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public ReplaceCollectionItemsHandler(
        IMediaCollectionRepository collections, IUserRepository users, IUnitOfWork uow)
    {
        _collections = collections;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(ReplaceCollectionItemsCommand c, CancellationToken ct)
    {
        var collection = await CollectionAccess.ForOwner(_collections, _users, c.CollectionId, c.ActorId, ct);
        if (collection.IsFailure) return Result<int>.Fail(collection.Error);

        // Order comes from position, so reordering a board is a re-send of the list.
        var items = c.MediaIds
            .Select((id, index) => new MediaCollectionItem(new MediaId(id), index))
            .ToList();

        var replaced = collection.Value.ReplaceItems(items);
        if (replaced.IsFailure) return Result<int>.Fail(replaced.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<int>.Ok(items.Count);
    }
}

public sealed class DeleteMediaCollectionHandler : ICommandHandler<DeleteMediaCollectionCommand, bool>
{
    private readonly IMediaCollectionRepository _collections;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public DeleteMediaCollectionHandler(
        IMediaCollectionRepository collections, IUserRepository users, IUnitOfWork uow)
    {
        _collections = collections;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteMediaCollectionCommand c, CancellationToken ct)
    {
        var collection = await CollectionAccess.ForOwner(_collections, _users, c.CollectionId, c.ActorId, ct);
        if (collection.IsFailure) return Result<bool>.Fail(collection.Error);

        // Deleting the folder does not delete the images. A collection is filing, and throwing
        // away a folder should never throw away what was filed in it.
        _collections.Remove(collection.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

internal static class CollectionAccess
{
    public static async Task<Result<MediaCollection>> ForOwner(
        IMediaCollectionRepository collections, IUserRepository users,
        Guid collectionId, Guid actorId, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveOwner(users, actorId, ct);
        if (actor.IsFailure) return Result<MediaCollection>.Fail(actor.Error);

        var collection = await collections.GetById(new MediaCollectionId(collectionId), ct);
        if (collection is null) return Result<MediaCollection>.Fail(ApplicationErrors.CollectionNotFound);

        // Not-found rather than forbidden for someone else's, as MediaAccess does: confirming
        // that an id exists is itself a small leak.
        if (collection.OwnerId != actor.Value.Id)
            return Result<MediaCollection>.Fail(ApplicationErrors.CollectionNotFound);

        return Result<MediaCollection>.Ok(collection);
    }
}

public static class MediaCollectionMapper
{
    public static MediaCollectionDto FromDomain(MediaCollection c) =>
        new(c.Id.Value, c.Name, c.Kind.ToString(), c.WorkItem?.Value,
            c.Items.OrderBy(i => i.Order).Select(i => i.Media.Value).ToList());
}
