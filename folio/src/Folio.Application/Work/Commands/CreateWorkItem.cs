using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

public sealed record CreateSoftwareProjectCommand(
    Guid ActorId, Guid PortfolioId, string Title, string Summary, string Slug,
    DateOnly Start, DateOnly? End, string? RepositoryUrl, string? LiveUrl,
    IReadOnlyList<Guid> TechnologyIds) : ICommand<Guid>;

public sealed record CreateMediaProductionCommand(
    Guid ActorId, Guid PortfolioId, string Title, string Summary, string Slug,
    DateOnly Start, DateOnly? End, Guid VideoId, int DurationSeconds, string Role,
    string? Client, IReadOnlyList<Guid> ToolIds) : ICommand<Guid>;

public sealed record CreateDesignWorkCommand(
    Guid ActorId, Guid PortfolioId, string Title, string Summary, string Slug,
    DateOnly Start, DateOnly? End, string Discipline, IReadOnlyList<Guid> GalleryIds,
    string? Client, IReadOnlyList<Guid> ToolIds) : ICommand<Guid>;

/// <summary>
/// Creation shares one pipeline across the three work kinds: validate the slug is free in
/// this portfolio, build the period, then delegate to the kind-specific factory.
/// </summary>
public abstract class CreateWorkItemHandler<TCommand> : ICommandHandler<TCommand, Guid>
    where TCommand : ICommand<Guid>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IUnitOfWork _uow;

    protected CreateWorkItemHandler(IPortfolioRepository portfolios, IWorkItemRepository work, IUnitOfWork uow)
    {
        _portfolios = portfolios;
        _work = work;
        _uow = uow;
    }

    protected abstract Guid ActorOf(TCommand command);
    protected abstract Guid PortfolioOf(TCommand command);
    protected abstract string SlugOf(TCommand command);
    protected abstract DateOnly StartOf(TCommand command);
    protected abstract DateOnly? EndOf(TCommand command);
    protected abstract Result<WorkItem> Build(PortfolioId portfolioId, Slug slug, DateRange period, TCommand command);

    public async Task<Result<Guid>> Handle(TCommand command, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, PortfolioOf(command), ActorOf(command), ct);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        var slug = Slug.Create(SlugOf(command));
        if (slug.IsFailure) return Result<Guid>.Fail(slug.Error);

        if (await _work.SlugExists(portfolio.Value.Id, slug.Value.Value, ct))
            return Result<Guid>.Fail(ApplicationErrors.WorkSlugTaken);

        var period = DateRange.Create(StartOf(command), EndOf(command));
        if (period.IsFailure) return Result<Guid>.Fail(period.Error);

        var built = Build(portfolio.Value.Id, slug.Value, period.Value, command);
        if (built.IsFailure) return Result<Guid>.Fail(built.Error);

        _work.Add(built.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(built.Value.Id.Value);
    }
}

public sealed class CreateSoftwareProjectHandler : CreateWorkItemHandler<CreateSoftwareProjectCommand>
{
    public CreateSoftwareProjectHandler(IPortfolioRepository portfolios, IWorkItemRepository work, IUnitOfWork uow)
        : base(portfolios, work, uow) { }

    protected override Guid ActorOf(CreateSoftwareProjectCommand c) => c.ActorId;
    protected override Guid PortfolioOf(CreateSoftwareProjectCommand c) => c.PortfolioId;
    protected override string SlugOf(CreateSoftwareProjectCommand c) => c.Slug;
    protected override DateOnly StartOf(CreateSoftwareProjectCommand c) => c.Start;
    protected override DateOnly? EndOf(CreateSoftwareProjectCommand c) => c.End;

    protected override Result<WorkItem> Build(
        PortfolioId portfolioId, Slug slug, DateRange period, CreateSoftwareProjectCommand c)
    {
        var repo = Mapping.Optional(c.RepositoryUrl, WebUrl.Create);
        if (repo.IsFailure) return Result<WorkItem>.Fail(repo.Error);

        var live = Mapping.Optional(c.LiveUrl, WebUrl.Create);
        if (live.IsFailure) return Result<WorkItem>.Fail(live.Error);

        var created = SoftwareProject.Create(portfolioId, c.Title, c.Summary, slug, period,
            c.TechnologyIds.Select(id => new TechnologyId(id)).ToList(), repo.Value, live.Value);

        return created.IsFailure
            ? Result<WorkItem>.Fail(created.Error)
            : Result<WorkItem>.Ok(created.Value);
    }
}

public sealed class CreateMediaProductionHandler : CreateWorkItemHandler<CreateMediaProductionCommand>
{
    public CreateMediaProductionHandler(IPortfolioRepository portfolios, IWorkItemRepository work, IUnitOfWork uow)
        : base(portfolios, work, uow) { }

    protected override Guid ActorOf(CreateMediaProductionCommand c) => c.ActorId;
    protected override Guid PortfolioOf(CreateMediaProductionCommand c) => c.PortfolioId;
    protected override string SlugOf(CreateMediaProductionCommand c) => c.Slug;
    protected override DateOnly StartOf(CreateMediaProductionCommand c) => c.Start;
    protected override DateOnly? EndOf(CreateMediaProductionCommand c) => c.End;

    protected override Result<WorkItem> Build(
        PortfolioId portfolioId, Slug slug, DateRange period, CreateMediaProductionCommand c)
    {
        var role = Mapping.ToEnum<ProductionRole>(c.Role, "work.role");
        if (role.IsFailure) return Result<WorkItem>.Fail(role.Error);

        var created = MediaProduction.Create(portfolioId, c.Title, c.Summary, slug, period,
            new MediaId(c.VideoId), TimeSpan.FromSeconds(c.DurationSeconds), role.Value,
            c.ToolIds.Select(id => new ToolId(id)).ToList(),
            string.IsNullOrWhiteSpace(c.Client) ? null : new ClientRef(c.Client.Trim()));

        return created.IsFailure
            ? Result<WorkItem>.Fail(created.Error)
            : Result<WorkItem>.Ok(created.Value);
    }
}

public sealed class CreateDesignWorkHandler : CreateWorkItemHandler<CreateDesignWorkCommand>
{
    public CreateDesignWorkHandler(IPortfolioRepository portfolios, IWorkItemRepository work, IUnitOfWork uow)
        : base(portfolios, work, uow) { }

    protected override Guid ActorOf(CreateDesignWorkCommand c) => c.ActorId;
    protected override Guid PortfolioOf(CreateDesignWorkCommand c) => c.PortfolioId;
    protected override string SlugOf(CreateDesignWorkCommand c) => c.Slug;
    protected override DateOnly StartOf(CreateDesignWorkCommand c) => c.Start;
    protected override DateOnly? EndOf(CreateDesignWorkCommand c) => c.End;

    protected override Result<WorkItem> Build(
        PortfolioId portfolioId, Slug slug, DateRange period, CreateDesignWorkCommand c)
    {
        var discipline = Mapping.ToEnum<DesignDiscipline>(c.Discipline, "work.discipline");
        if (discipline.IsFailure) return Result<WorkItem>.Fail(discipline.Error);

        var created = DesignWork.Create(portfolioId, c.Title, c.Summary, slug, period, discipline.Value,
            c.GalleryIds.Select(id => new MediaId(id)).ToList(),
            c.ToolIds.Select(id => new ToolId(id)).ToList(),
            string.IsNullOrWhiteSpace(c.Client) ? null : new ClientRef(c.Client.Trim()));

        return created.IsFailure
            ? Result<WorkItem>.Fail(created.Error)
            : Result<WorkItem>.Ok(created.Value);
    }
}
