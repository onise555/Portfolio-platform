using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Application.Taxonomy;

// BUILD-PLAN M17: a technology's website and icon are facts about the technology, so they live
// on the taxonomy and are edited there rather than repeated on every work item that uses it.

public sealed record SetTechnologyPresentationCommand(
    Guid ActorId, Guid TechnologyId, string? WebsiteUrl, string? Icon) : ICommand<bool>;

public sealed record SetToolPresentationCommand(
    Guid ActorId, Guid ToolId, string? WebsiteUrl, string? Icon) : ICommand<bool>;

public sealed class SetTechnologyPresentationHandler : ICommandHandler<SetTechnologyPresentationCommand, bool>
{
    private readonly ITechnologyRepository _technologies;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public SetTechnologyPresentationHandler(
        ITechnologyRepository technologies, IUserRepository users, IUnitOfWork uow)
    {
        _technologies = technologies;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetTechnologyPresentationCommand c, CancellationToken ct)
    {
        // Shared vocabulary: one list for the whole system, so only an administrator edits it.
        var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var technology = await _technologies.GetById(new TechnologyId(c.TechnologyId), ct);
        if (technology is null) return Result<bool>.Fail(ApplicationErrors.TechnologyNotFound);

        var set = technology.SetPresentation(c.WebsiteUrl, c.Icon);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class SetToolPresentationHandler : ICommandHandler<SetToolPresentationCommand, bool>
{
    private readonly IToolRepository _tools;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public SetToolPresentationHandler(IToolRepository tools, IUserRepository users, IUnitOfWork uow)
    {
        _tools = tools;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetToolPresentationCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var tool = await _tools.GetById(new ToolId(c.ToolId), ct);
        if (tool is null) return Result<bool>.Fail(ApplicationErrors.ToolNotFound);

        var set = tool.SetPresentation(c.WebsiteUrl, c.Icon);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
