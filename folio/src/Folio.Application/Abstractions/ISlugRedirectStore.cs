namespace Folio.Application.Abstractions;

public interface ISlugRedirectStore
{
    /// <summary>The current slug for a portfolio that used to live at <paramref name="oldSlug"/>.</summary>
    Task<string?> ResolvePortfolio(string oldSlug, CancellationToken ct);

    Task<string?> ResolveWorkItem(string portfolioSlug, string oldSlug, CancellationToken ct);

    /// <summary>
    /// Every redirect the system wrote for this portfolio: the addresses the portfolio itself
    /// left, and those its pieces left - under its current slug or any it used to have.
    /// </summary>
    Task<IReadOnlyList<Contracts.SystemRedirectDto>> List(string portfolioSlug, CancellationToken ct);
}
