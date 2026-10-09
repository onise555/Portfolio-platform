using Folio.Domain.Common;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// The address the site is served at, for the links a message carries - a reset link, the admin
/// a welcome points to, the screen a notice opens.
///
/// <para>A mail client has no page to resolve a relative link against, so the bare
/// <c>/reset-password?...</c> a fresh install used to send opened nothing. The order: the canonical
/// host the owner set in Site settings (for this portfolio when there is one, else the instance's);
/// then the first entry of <c>Cors:Origins</c>, which is server configuration - the frontend's own
/// address, checked at startup - and so cannot be steered by a request. Never the request's Host
/// header: a reset link built from it is the classic way to send somebody's credential to an
/// attacker's domain. When neither is known the caller falls back to what it did before.</para>
/// </summary>
public sealed class PublicOrigin
{
    private readonly IConfiguration? _configuration;

    public PublicOrigin(IConfiguration? configuration = null) => _configuration = configuration;

    public async Task<string?> Resolve(FolioDbContext db, PortfolioId? portfolioId, CancellationToken ct)
    {
        var settings = db.SiteSettings.AsNoTracking().Where(s => s.CanonicalHost != null && s.CanonicalHost.Length > 0);

        string? host = null;
        if (portfolioId is { } id)
            host = await settings.Where(s => s.PortfolioId == id).Select(s => s.CanonicalHost).FirstOrDefaultAsync(ct);
        host ??= await settings.Select(s => s.CanonicalHost).FirstOrDefaultAsync(ct);

        if (!string.IsNullOrWhiteSpace(host))
        {
            var trimmed = host.Trim().TrimEnd('/');
            return trimmed.Contains("://", StringComparison.Ordinal) ? trimmed : $"https://{trimmed}";
        }

        return Configured;
    }

    /// <summary>The frontend's address from configuration, or null when none is usable.</summary>
    public string? Configured =>
        (_configuration?.GetSection("Cors:Origins").Get<string[]>() ?? Array.Empty<string>())
            .Select(o => o.Trim().TrimEnd('/'))
            .FirstOrDefault(o => Uri.TryCreate(o, UriKind.Absolute, out var u)
                                 && (string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) || string.Equals(u.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal))
                                 && string.Equals(u.AbsolutePath, "/", StringComparison.Ordinal));
}
