using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

/// <summary>
/// SPEC 19: the profile in another language - headline, bio, availability note and the
/// section titles the owner gave. Upsert, as for a work item; a translation into the
/// portfolio's own language is refused.
/// </summary>
public sealed record SetProfileTranslationCommand(
    Guid ActorId, Guid PortfolioId, string Language,
    string? Headline, string? Bio, string? AvailabilityNote,
    IReadOnlyDictionary<string, string>? SectionTitles,
    IReadOnlyDictionary<string, FaceTranslationDto>? Faces = null,
    string? ResponseTime = null, string? Location = null) : ICommand<bool>;

public sealed record RemoveProfileTranslationCommand(Guid ActorId, Guid PortfolioId, string Language) : ICommand<bool>;

public sealed class SetProfileTranslationHandler : PortfolioCommandHandler<SetProfileTranslationCommand>
{
    private readonly IDateTimeProvider _clock;

    public SetProfileTranslationHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions,
        IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(SetProfileTranslationCommand c) => c.ActorId;
    protected override Guid PortfolioOf(SetProfileTranslationCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, SetProfileTranslationCommand c)
    {
        var translation = ProfileTranslation.Create(
            c.Language, c.Headline, c.Bio, c.AvailabilityNote, c.SectionTitles,
            c.Faces?.ToDictionary(kv => kv.Key, kv => new FaceTranslation(kv.Value.Headline, kv.Value.Bio), StringComparer.Ordinal),
            c.ResponseTime, c.Location);
        if (translation.IsFailure) return translation;
        return portfolio.SetProfileTranslation(translation.Value, _clock);
    }
}

public sealed class RemoveProfileTranslationHandler : PortfolioCommandHandler<RemoveProfileTranslationCommand>
{
    private readonly IDateTimeProvider _clock;

    public RemoveProfileTranslationHandler(
        IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions,
        IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(RemoveProfileTranslationCommand c) => c.ActorId;
    protected override Guid PortfolioOf(RemoveProfileTranslationCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, RemoveProfileTranslationCommand c) =>
        portfolio.RemoveProfileTranslation(c.Language, _clock);
}
