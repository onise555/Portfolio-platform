using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ReplacePortfolioLanguagesCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<LanguageDto> Entries) : ICommand<bool>;

public sealed class ReplacePortfolioLanguagesHandler : PortfolioCommandHandler<ReplacePortfolioLanguagesCommand>
{
    private readonly IDateTimeProvider _clock;

    public ReplacePortfolioLanguagesHandler(IPortfolioRepository portfolios, IUnitOfWork uow, IEntityVersions versions, IRequestPreconditions preconditions, IDateTimeProvider clock)
        : base(portfolios, uow, versions, preconditions) => _clock = clock;

    protected override Guid ActorOf(ReplacePortfolioLanguagesCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioLanguagesCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ReplacePortfolioLanguagesCommand c)
    {
        var entries = Mapping.All(c.Entries, dto =>
        {
            var proficiency = Mapping.ToEnum<LanguageProficiency>(dto.Proficiency, "language.proficiency");
            return proficiency.IsFailure
                ? Result<LanguageSkill>.Fail(proficiency.Error)
                : LanguageSkill.Create(dto.Name, proficiency.Value);
        });
        if (entries.IsFailure) return entries;

        return portfolio.ReplaceLanguages(entries.Value, _clock);
    }
}
