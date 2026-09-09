using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record UpdatePortfolioContactCommand(
    Guid ActorId, Guid PortfolioId, string Email, string? Phone, string? BookingUrl,
    IReadOnlyList<SocialLinkDto> Socials) : ICommand<bool>;

public sealed class UpdatePortfolioContactHandler : PortfolioCommandHandler<UpdatePortfolioContactCommand>
{
    private readonly IDateTimeProvider _clock;

    public UpdatePortfolioContactHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(UpdatePortfolioContactCommand c) => c.ActorId;
    protected override Guid PortfolioOf(UpdatePortfolioContactCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, UpdatePortfolioContactCommand c)
    {
        var email = EmailAddress.Create(c.Email);
        if (email.IsFailure) return email;

        var phone = Mapping.Optional(c.Phone, PhoneNumber.Create);
        if (phone.IsFailure) return phone;

        var booking = Mapping.Optional(c.BookingUrl, WebUrl.Create);
        if (booking.IsFailure) return booking;

        var links = Mapping.All(c.Socials, dto =>
        {
            var kind = Mapping.ToEnum<SocialKind>(dto.Kind, "social.kind");
            if (kind.IsFailure) return Result<SocialLink>.Fail(kind.Error);

            var url = WebUrl.Create(dto.Url);
            if (url.IsFailure) return Result<SocialLink>.Fail(url.Error);

            return SocialLink.Create(kind.Value, url.Value, dto.Label);
        });
        if (links.IsFailure) return links;

        var contact = ContactInfo.Create(email.Value, links.Value, phone.Value, booking.Value);
        if (contact.IsFailure) return contact;

        return portfolio.UpdateContact(contact.Value, _clock);
    }
}
