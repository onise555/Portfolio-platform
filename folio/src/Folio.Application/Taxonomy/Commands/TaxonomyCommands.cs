using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Taxonomy;

// Technologies and tools are shared reference data: one vocabulary for the whole instance, so
// renaming "C#" once fixes it everywhere. That is also why writing to it is an administrator
// action — with a thousand accounts editing freely you would end up with "C#", "C sharp" and
// "csharp" as three unrelated entries, and every skills list would be a lie.

public sealed record CreateTechnologyCommand(Guid ActorId, string Name, string Slug, string Category) : ICommand<Guid>;
public sealed record UpdateTechnologyCommand(Guid ActorId, Guid TechnologyId, string Name, string Slug, string Category, int? Order = null) : ICommand<bool>;
public sealed record DeleteTechnologyCommand(Guid ActorId, Guid TechnologyId) : ICommand<bool>;

public sealed record CreateToolCommand(Guid ActorId, string Name, string Slug, string Category) : ICommand<Guid>;
public sealed record UpdateToolCommand(Guid ActorId, Guid ToolId, string Name, string Slug, string Category, int? Order = null) : ICommand<bool>;
public sealed record DeleteToolCommand(Guid ActorId, Guid ToolId) : ICommand<bool>;

public sealed class CreateTechnologyHandler : ICommandHandler<CreateTechnologyCommand, Guid>
{
    private readonly ITechnologyRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public CreateTechnologyHandler(ITechnologyRepository repo, IUserRepository users, IUnitOfWork uow)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateTechnologyCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<Guid>.Fail(admin.Error);

        if (await _repo.NameExists(c.Name?.Trim() ?? string.Empty, ct))
            return Result<Guid>.Fail(ApplicationErrors.TaxonomyNameTaken);

        var category = Mapping.ToEnum<TechCategory>(c.Category, "taxonomy.category");
        if (category.IsFailure) return Result<Guid>.Fail(category.Error);

        // Checked here as well as by the unique index. Without it the index still refuses the row,
        // but it does so as a DbUpdateException that escapes as a 500 - telling the caller the
        // server broke when what actually happened is that they picked a name already in use.
        // Disciplines and tags have always checked; these two could not, because the port had no
        // way to ask.
        if (await _repo.SlugExists(c.Slug, ct))
            return Result<Guid>.Fail(ApplicationErrors.TaxonomySlugTaken);

        var technology = Technology.Create(c.Name, c.Slug, category.Value);
        if (technology.IsFailure) return Result<Guid>.Fail(technology.Error);

        _repo.Add(technology.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(technology.Value.Id.Value);
    }
}

public sealed class UpdateTechnologyHandler : ICommandHandler<UpdateTechnologyCommand, bool>
{
    private readonly ITechnologyRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public UpdateTechnologyHandler(ITechnologyRepository repo, IUserRepository users, IUnitOfWork uow)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateTechnologyCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var technology = await _repo.GetById(new TechnologyId(c.TechnologyId), ct);
        if (technology is null) return Result<bool>.Fail(ApplicationErrors.TechnologyNotFound);

        var category = Mapping.ToEnum<TechCategory>(c.Category, "taxonomy.category");
        if (category.IsFailure) return Result<bool>.Fail(category.Error);

        if (c.Slug != technology.Slug.Value && await _repo.SlugExists(c.Slug, ct))
            return Result<bool>.Fail(ApplicationErrors.TaxonomySlugTaken);

        var renamed = technology.Rename(c.Name, c.Slug, category.Value);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        if (c.Order is { } order)
        {
            var moved = technology.Reorder(order);
            if (moved.IsFailure) return Result<bool>.Fail(moved.Error);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DeleteTechnologyHandler : ICommandHandler<DeleteTechnologyCommand, bool>
{
    private readonly ITechnologyRepository _repo;
    private readonly IUserRepository _users;
    private readonly IReferenceGuard _guard;
    private readonly IUnitOfWork _uow;

    public DeleteTechnologyHandler(
        ITechnologyRepository repo, IUserRepository users, IReferenceGuard guard, IUnitOfWork uow)
    {
        _repo = repo;
        _users = users;
        _guard = guard;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteTechnologyCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var technology = await _repo.GetById(new TechnologyId(c.TechnologyId), ct);
        if (technology is null) return Result<bool>.Fail(ApplicationErrors.TechnologyNotFound);

        // Skills and tech stacks reference this by id — across every account. Deleting it anyway
        // would leave them pointing at nothing, in portfolios the deleter has never seen.
        var usages = await _guard.CountUsages(ReferencedResource.Technology, c.TechnologyId, ct);
        if (usages > 0) return Result<bool>.Fail(ApplicationErrors.InUse("technology.in_use", usages));

        _repo.Remove(technology);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class CreateToolHandler : ICommandHandler<CreateToolCommand, Guid>
{
    private readonly IToolRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public CreateToolHandler(IToolRepository repo, IUserRepository users, IUnitOfWork uow)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateToolCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<Guid>.Fail(admin.Error);

        if (await _repo.NameExists(c.Name?.Trim() ?? string.Empty, ct))
            return Result<Guid>.Fail(ApplicationErrors.TaxonomyNameTaken);

        var category = Mapping.ToEnum<ToolCategory>(c.Category, "taxonomy.category");
        if (category.IsFailure) return Result<Guid>.Fail(category.Error);

        if (await _repo.SlugExists(c.Slug, ct))
            return Result<Guid>.Fail(ApplicationErrors.TaxonomySlugTaken);

        var tool = Tool.Create(c.Name, c.Slug, category.Value);
        if (tool.IsFailure) return Result<Guid>.Fail(tool.Error);

        _repo.Add(tool.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(tool.Value.Id.Value);
    }
}

public sealed class UpdateToolHandler : ICommandHandler<UpdateToolCommand, bool>
{
    private readonly IToolRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public UpdateToolHandler(IToolRepository repo, IUserRepository users, IUnitOfWork uow)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateToolCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var tool = await _repo.GetById(new ToolId(c.ToolId), ct);
        if (tool is null) return Result<bool>.Fail(ApplicationErrors.ToolNotFound);

        var category = Mapping.ToEnum<ToolCategory>(c.Category, "taxonomy.category");
        if (category.IsFailure) return Result<bool>.Fail(category.Error);

        if (c.Slug != tool.Slug.Value && await _repo.SlugExists(c.Slug, ct))
            return Result<bool>.Fail(ApplicationErrors.TaxonomySlugTaken);

        var renamed = tool.Rename(c.Name, c.Slug, category.Value);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        if (c.Order is { } order)
        {
            var moved = tool.Reorder(order);
            if (moved.IsFailure) return Result<bool>.Fail(moved.Error);
        }

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DeleteToolHandler : ICommandHandler<DeleteToolCommand, bool>
{
    private readonly IToolRepository _repo;
    private readonly IUserRepository _users;
    private readonly IReferenceGuard _guard;
    private readonly IUnitOfWork _uow;

    public DeleteToolHandler(IToolRepository repo, IUserRepository users, IReferenceGuard guard, IUnitOfWork uow)
    {
        _repo = repo;
        _users = users;
        _guard = guard;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteToolCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var tool = await _repo.GetById(new ToolId(c.ToolId), ct);
        if (tool is null) return Result<bool>.Fail(ApplicationErrors.ToolNotFound);

        var usages = await _guard.CountUsages(ReferencedResource.Tool, c.ToolId, ct);
        if (usages > 0) return Result<bool>.Fail(ApplicationErrors.InUse("tool.in_use", usages));

        _repo.Remove(tool);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
