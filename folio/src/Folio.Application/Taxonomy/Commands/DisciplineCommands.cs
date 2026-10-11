using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Taxonomy;

// Disciplines are the fourth shared vocabulary and the newest. They exist because they replaced
// an enum: adding "Shader Work" as a fifth field of practice used to be a deploy. Administrator
// only, for the same reason as the other three - one instance, one vocabulary, and three
// spellings of "Storyboard" would make every filter that uses it lie.

public sealed record CreateDisciplineCommand(Guid ActorId, string Name, string Slug, int Order) : ICommand<Guid>;

public sealed record UpdateDisciplineCommand(
    Guid ActorId, Guid DisciplineId, string Name, string Slug, int Order) : ICommand<bool>;

public sealed record DeleteDisciplineCommand(Guid ActorId, Guid DisciplineId) : ICommand<bool>;

public sealed class CreateDisciplineHandler : ICommandHandler<CreateDisciplineCommand, Guid>
{
    private readonly IDisciplineRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public CreateDisciplineHandler(IDisciplineRepository repo, IUserRepository users, IUnitOfWork uow)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateDisciplineCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<Guid>.Fail(admin.Error);

        var slug = Slug.Create(c.Slug);
        if (slug.IsFailure) return Result<Guid>.Fail(slug.Error);

        if (await _repo.NameExists(c.Name?.Trim() ?? string.Empty, ct))
            return Result<Guid>.Fail(ApplicationErrors.TaxonomyNameTaken);

        // A slug addresses a filter and a URL, so a collision is a routing bug rather than a
        // cosmetic one. Checked here for a readable 409; the unique index is what actually holds
        // it against two requests arriving together.
        if (await _repo.SlugExists(slug.Value.Value, ct))
            return Result<Guid>.Fail(ApplicationErrors.TaxonomySlugTaken);

        var discipline = Discipline.Create(c.Name, slug.Value, c.Order);
        if (discipline.IsFailure) return Result<Guid>.Fail(discipline.Error);

        _repo.Add(discipline.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(discipline.Value.Id.Value);
    }
}

public sealed class UpdateDisciplineHandler : ICommandHandler<UpdateDisciplineCommand, bool>
{
    private readonly IDisciplineRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public UpdateDisciplineHandler(IDisciplineRepository repo, IUserRepository users, IUnitOfWork uow)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateDisciplineCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var discipline = await _repo.GetById(new DisciplineId(c.DisciplineId), ct);
        if (discipline is null) return Result<bool>.Fail(ApplicationErrors.DisciplineNotFound);

        var slug = Slug.Create(c.Slug);
        if (slug.IsFailure) return Result<bool>.Fail(slug.Error);

        // Only a change of slug can collide. Comparing first means renaming a discipline without
        // touching its slug does not fail against itself.
        if (slug.Value.Value != discipline.Slug.Value && await _repo.SlugExists(slug.Value.Value, ct))
            return Result<bool>.Fail(ApplicationErrors.TaxonomySlugTaken);

        var renamed = discipline.Rename(c.Name, slug.Value, c.Order);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DeleteDisciplineHandler : ICommandHandler<DeleteDisciplineCommand, bool>
{
    private readonly IDisciplineRepository _repo;
    private readonly IUserRepository _users;
    private readonly IReferenceGuard _guard;
    private readonly IUnitOfWork _uow;

    public DeleteDisciplineHandler(
        IDisciplineRepository repo, IUserRepository users, IReferenceGuard guard, IUnitOfWork uow)
    {
        _repo = repo;
        _users = users;
        _guard = guard;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteDisciplineCommand c, CancellationToken ct)
    {
        var admin = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (admin.IsFailure) return Result<bool>.Fail(admin.Error);

        var discipline = await _repo.GetById(new DisciplineId(c.DisciplineId), ct);
        if (discipline is null) return Result<bool>.Fail(ApplicationErrors.DisciplineNotFound);

        // Work items are filed under this, design facets name it, and portfolio sections filter
        // on it. The last is the quiet one: deleting a discipline a section filters on does not
        // error anywhere, it empties a band of the front page until somebody notices.
        var usages = await _guard.CountUsages(ReferencedResource.Discipline, c.DisciplineId, ct);
        if (usages > 0) return Result<bool>.Fail(ApplicationErrors.InUse("discipline.in_use", usages));

        _repo.Remove(discipline);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
