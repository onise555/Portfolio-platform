using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Application.Portfolios;

public sealed record ReplacePortfolioEducationCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<EducationDto> Entries) : ICommand<bool>;

public sealed class ReplacePortfolioEducationHandler : PortfolioCommandHandler<ReplacePortfolioEducationCommand>
{
    public ReplacePortfolioEducationHandler(IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(portfolios, uow) { }

    protected override Guid ActorOf(ReplacePortfolioEducationCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioEducationCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ReplacePortfolioEducationCommand c)
    {
        var entries = Mapping.All(c.Entries, dto =>
        {
            var period = DateRange.Create(dto.Start, dto.End);
            return period.IsFailure
                ? Result<EducationEntry>.Fail(period.Error)
                : EducationEntry.Create(dto.Institution, dto.Program, period.Value, dto.Description);
        });
        if (entries.IsFailure) return entries;

        return portfolio.ReplaceEducation(entries.Value);
    }
}
