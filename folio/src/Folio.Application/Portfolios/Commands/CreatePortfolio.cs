using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record CreatePortfolioCommand(
    Guid OwnerId, string Slug, string FullName, string? Headline, string Email) : ICommand<Guid>;

public sealed class CreatePortfolioHandler : ICommandHandler<CreatePortfolioCommand, Guid>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public CreatePortfolioHandler(IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreatePortfolioCommand command, CancellationToken ct)
    {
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
