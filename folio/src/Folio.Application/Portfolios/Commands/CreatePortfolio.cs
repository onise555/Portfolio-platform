using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Users;

namespace Folio.Application.Portfolios;

public sealed record CreatePortfolioCommand(
    Guid OwnerId, string Slug, string FullName, string? Headline, string Email) : ICommand<Guid>;

public sealed class CreatePortfolioHandler : ICommandHandler<CreatePortfolioCommand, Guid>
{
    /// <summary>A collaborator helps on someone else's portfolio and keeps none (docs/ROLES.md).</summary>
    public static readonly Error CollaboratorsOwnNone = new("portfolio.collaborator_owns_none",
        "A collaborator helps on a portfolio someone else owns and cannot make one of their own.");

    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;
    private readonly IUserRepository? _users;

    public CreatePortfolioHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IUserRepository? users = null)
    {
        _portfolios = portfolios;
        _uow = uow;
        _users = users;
    }

    public async Task<Result<Guid>> Handle(CreatePortfolioCommand command, CancellationToken ct)
    {
        if (_users is not null && await _users.GetById(new UserId(command.OwnerId), ct) is { Role: UserRole.Collaborator })
            return Result<Guid>.Fail(CollaboratorsOwnNone);

        var slug = Slug.Create(command.Slug);
        if (slug.IsFailure) return Result<Guid>.Fail(slug.Error);

        if (await _portfolios.SlugExists(slug.Value.Value, ct))
            return Result<Guid>.Fail(ApplicationErrors.PortfolioSlugTaken);

        var profile = Profile.Create(command.FullName, command.Headline);
        if (profile.IsFailure) return Result<Guid>.Fail(profile.Error);

        var email = EmailAddress.Create(command.Email);
        if (email.IsFailure) return Result<Guid>.Fail(email.Error);

        var contact = ContactInfo.Create(email.Value);
        if (contact.IsFailure) return Result<Guid>.Fail(contact.Error);

        var portfolio = Portfolio.Create(new UserId(command.OwnerId), slug.Value, profile.Value, contact.Value);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        _portfolios.Add(portfolio.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(portfolio.Value.Id.Value);
    }
}
