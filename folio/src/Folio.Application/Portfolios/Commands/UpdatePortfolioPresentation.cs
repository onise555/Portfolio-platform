using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;

namespace Folio.Application.Portfolios;

/// <summary>
/// The two parts of a portfolio that had a place in the model and no way in from outside.
///
/// <para>A portfolio could be published while being unable to say what its own page is called,
/// so the title a search engine showed was whatever the renderer guessed. And awards had a type,
/// a column and a limit, and no route - which is the same as not having them.</para>
/// </summary>
public sealed record UpdatePortfolioSeoCommand(
    Guid ActorId, Guid PortfolioId, string? MetaTitle, string? MetaDescription) : ICommand<bool>;

public sealed record ReplacePortfolioAwardsCommand(
    Guid ActorId, Guid PortfolioId, IReadOnlyList<AwardDto> Awards) : ICommand<bool>;

public sealed class UpdatePortfolioSeoHandler : PortfolioCommandHandler<UpdatePortfolioSeoCommand>
{
    public UpdatePortfolioSeoHandler(IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(portfolios, uow) { }

    protected override Guid ActorOf(UpdatePortfolioSeoCommand c) => c.ActorId;
    protected override Guid PortfolioOf(UpdatePortfolioSeoCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, UpdatePortfolioSeoCommand c)
    {
        var seo = SeoMetadata.Create(c.MetaTitle, c.MetaDescription);
        return seo.IsFailure ? seo : portfolio.UpdateSeo(seo.Value);
    }
}

public sealed class ReplacePortfolioAwardsHandler : PortfolioCommandHandler<ReplacePortfolioAwardsCommand>
{
    public ReplacePortfolioAwardsHandler(IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(portfolios, uow) { }

    protected override Guid ActorOf(ReplacePortfolioAwardsCommand c) => c.ActorId;
    protected override Guid PortfolioOf(ReplacePortfolioAwardsCommand c) => c.PortfolioId;

    protected override Result Apply(Portfolio portfolio, ReplacePortfolioAwardsCommand c)
    {
        var entries = Mapping.All(c.Awards, dto =>
        {
            var url = Mapping.Optional(dto.Url, WebUrl.Create);
            if (url.IsFailure) return Result<AwardEntry>.Fail(url.Error);

            return AwardEntry.Create(dto.Title, dto.Issuer, dto.ReceivedOn, dto.Note, url.Value);
        });

        return entries.IsFailure ? entries : portfolio.ReplaceAwards(entries.Value);
    }
}
