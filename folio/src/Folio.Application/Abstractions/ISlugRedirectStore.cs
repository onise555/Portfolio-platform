namespace Folio.Application.Abstractions;

public interface ISlugRedirectStore
{
    /// <summary>The current slug for a portfolio that used to live at <paramref name="oldSlug"/>.</summary>
    Task<string?> ResolvePortfolio(string oldSlug, CancellationToken ct);

    Task<string?> ResolveWorkItem(string portfolioSlug, string oldSlug, CancellationToken ct);
}
