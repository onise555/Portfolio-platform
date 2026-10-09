using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record UpdatePortfolioProfileCommand(
    Guid ActorId, Guid PortfolioId, string FullName, string? Headline, string? Bio,
    Guid? AvatarId, string? Location, string Availability, string? AvailabilityNote,
    string? ResponseTime = null) : ICommand<bool>;

public sealed class UpdatePortfolioProfileHandler : PortfolioCommandHandler<UpdatePortfolioProfileCommand>
{
    private readonly IDateTimeProvider _clock;

    public UpdatePortfolioProfileHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(UpdatePortfolioProfileCommand c) => c.ActorId;
    protected override Guid PortfolioOf(UpdatePortfolioProfileCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, UpdatePortfolioProfileCommand c)
    {
        var availability = Mapping.ToEnum<AvailabilityStatus>(c.Availability, "profile.availability");
        if (availability.IsFailure) return availability;

        var profile = Profile.Create(c.FullName, c.Headline, c.Bio,
            c.AvatarId is null ? null : new MediaId(c.AvatarId.Value),
            c.Location, availability.Value, c.AvailabilityNote, c.ResponseTime);
        if (profile.IsFailure) return profile;

        return portfolio.UpdateProfile(profile.Value, _clock);
    }
}
