using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

// Kind-specific edits. Each verifies the item really is that kind before touching it, so a
// mistyped id answers work.wrong_kind instead of silently doing nothing.

public sealed record UpdateSoftwareProjectCommand(
    Guid ActorId, Guid WorkItemId, string? RepositoryUrl, string? LiveUrl,
    IReadOnlyList<Guid> TechnologyIds) : ICommand<bool>;

public sealed class UpdateSoftwareProjectHandler : ICommandHandler<UpdateSoftwareProjectCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public UpdateSoftwareProjectHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateSoftwareProjectCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForOwner<SoftwareProject>(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var repo = Mapping.Optional(c.RepositoryUrl, WebUrl.Create);
        if (repo.IsFailure) return Result<bool>.Fail(repo.Error);

        var live = Mapping.Optional(c.LiveUrl, WebUrl.Create);
        if (live.IsFailure) return Result<bool>.Fail(live.Error);

        var links = loaded.Value.UpdateLinks(repo.Value, live.Value);
        if (links.IsFailure) return Result<bool>.Fail(links.Error);

        var tech = loaded.Value.ReplaceTechStack(c.TechnologyIds.Select(id => new TechnologyId(id)).ToList());
        if (tech.IsFailure) return Result<bool>.Fail(tech.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed record UpdateMediaProductionCommand(
    Guid ActorId, Guid WorkItemId, Guid VideoId, int DurationSeconds, string Role,
    string? Client, IReadOnlyList<Guid> ToolIds) : ICommand<bool>;

public sealed class UpdateMediaProductionHandler : ICommandHandler<UpdateMediaProductionCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public UpdateMediaProductionHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateMediaProductionCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForOwner<MediaProduction>(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var role = Mapping.ToEnum<ProductionRole>(c.Role, "work.role");
        if (role.IsFailure) return Result<bool>.Fail(role.Error);

        var updated = loaded.Value.UpdateProduction(new MediaId(c.VideoId),
            TimeSpan.FromSeconds(c.DurationSeconds), role.Value,
            string.IsNullOrWhiteSpace(c.Client) ? null : new ClientRef(c.Client.Trim()));
        if (updated.IsFailure) return Result<bool>.Fail(updated.Error);

        var tools = loaded.Value.ReplaceTools(c.ToolIds.Select(id => new ToolId(id)).ToList());
        if (tools.IsFailure) return Result<bool>.Fail(tools.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed record UpdateDesignWorkCommand(
    Guid ActorId, Guid WorkItemId, string Discipline, IReadOnlyList<Guid> GalleryIds,
    string? Client, IReadOnlyList<Guid> ToolIds) : ICommand<bool>;

public sealed class UpdateDesignWorkHandler : ICommandHandler<UpdateDesignWorkCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public UpdateDesignWorkHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateDesignWorkCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForOwner<DesignWork>(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var discipline = Mapping.ToEnum<DesignDiscipline>(c.Discipline, "work.discipline");
        if (discipline.IsFailure) return Result<bool>.Fail(discipline.Error);

        var updated = loaded.Value.UpdateDesign(discipline.Value,
            string.IsNullOrWhiteSpace(c.Client) ? null : new ClientRef(c.Client.Trim()));
        if (updated.IsFailure) return Result<bool>.Fail(updated.Error);

        var gallery = loaded.Value.ReplaceGallery(c.GalleryIds.Select(id => new MediaId(id)).ToList());
        if (gallery.IsFailure) return Result<bool>.Fail(gallery.Error);

        var tools = loaded.Value.ReplaceTools(c.ToolIds.Select(id => new ToolId(id)).ToList());
        if (tools.IsFailure) return Result<bool>.Fail(tools.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
