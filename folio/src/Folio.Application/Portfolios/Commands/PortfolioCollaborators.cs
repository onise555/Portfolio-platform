using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;

namespace Folio.Application.Portfolios;

/// <summary>
/// The owner lets someone help (docs/ROLES.md): an existing, active account whose role is
/// Collaborator, named by its email. The account is made where accounts are made - an
/// administrator's Users screen - so this never creates one; it only opens the portfolio's drafts
/// and library to it. Owner only.
/// </summary>
public sealed record AddPortfolioCollaboratorCommand(Guid ActorId, Guid PortfolioId, string Email) : ICommand<bool>;

public sealed class AddPortfolioCollaboratorHandler : PortfolioCommandHandler<AddPortfolioCollaboratorCommand>
{
    public static readonly Error NoAccount = new("portfolio.collaborator_no_account",
        "No account has this email. An administrator makes it first, with the role Collaborator.");
    public static readonly Error WrongRole = new("portfolio.collaborator_role",
        "Only an account whose role is Collaborator can help on a portfolio.");
    public static readonly Error Inactive = new("portfolio.collaborator_inactive",
        "This account is suspended or closed, so it cannot help on the portfolio.");

    private readonly IUserRepository _users;
    private readonly IDateTimeProvider _clock;

    public AddPortfolioCollaboratorHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions,
        IRequestPreconditions preconditions, IUserRepository users, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions)
    {
        _users = users;
        _clock = clock;
    }

    protected override Guid ActorOf(AddPortfolioCollaboratorCommand c) => c.ActorId;
    protected override Guid PortfolioOf(AddPortfolioCollaboratorCommand c) => c.PortfolioId;

    protected override async Task<Result> ApplyAsync(Portfolio portfolio, AddPortfolioCollaboratorCommand c, CancellationToken ct)
    {
        var user = string.IsNullOrWhiteSpace(c.Email) ? null : await _users.GetByEmail(c.Email.Trim(), ct);
        if (user is null) return Result.Fail(NoAccount);
        if (user.Role != UserRole.Collaborator) return Result.Fail(WrongRole);
        if (user.Status != UserStatus.Active) return Result.Fail(Inactive);
        return portfolio.AddCollaborator(user.Id, _clock);
    }
}

/// <summary>The owner stops someone helping. What they made stays: it was the owner's all along.</summary>
public sealed record RemovePortfolioCollaboratorCommand(Guid ActorId, Guid PortfolioId, Guid UserId) : ICommand<bool>;

public sealed class RemovePortfolioCollaboratorHandler : PortfolioCommandHandler<RemovePortfolioCollaboratorCommand>
{
    public RemovePortfolioCollaboratorHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions)
        : base(portfolios, uow, versions, preconditions) { }

    protected override Guid ActorOf(RemovePortfolioCollaboratorCommand c) => c.ActorId;
    protected override Guid PortfolioOf(RemovePortfolioCollaboratorCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, RemovePortfolioCollaboratorCommand c) =>
        portfolio.RemoveCollaborator(new UserId(c.UserId));
}
